//! Auto-actualización y compilación del servidor.
//!
//! - Descarga el código fuente desde GitHub (ZIP, sin necesitar Git).
//! - Provisiona automáticamente un .NET 8 SDK privado si el equipo no lo tiene.
//! - Publica el servidor como aplicación self-contained (no requiere .NET instalado).
//! - Detecta commits nuevos sin fallar cuando el repositorio todavía está vacío.

use reqwest::blocking::Client;
use serde::Serialize;
use serde_json::Value;
use std::collections::VecDeque;
use std::fs;
use std::io::{BufRead, BufReader};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::atomic::Ordering;
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use tauri::State;
use url::Url;

use super::{
    hidden_cmd, is_port_open, load_settings, resolve_server_dir, start_server_process,
    stop_server_process, GlupySettings, ServerState,
};

#[cfg(windows)]
use std::os::windows::process::CommandExt;
#[cfg(windows)]
const CREATE_NO_WINDOW: u32 = 0x0800_0000;

pub const DEFAULT_REPO_URL: &str = "https://github.com/jhon1466/glupy-ps";
pub const DEFAULT_BRANCH: &str = "main";
const SERVER_PROJECT: &str = "src/GlupyPS.Server/GlupyPS.Server.csproj";
const COMMIT_MARKER: &str = ".glupy-commit";
const DOTNET_CHANNEL: &str = "8.0";

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct CommitInfo {
    pub sha: String,
    pub message: String,
    pub author: String,
    pub date: String,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct UpdateInfo {
    pub checked_at: u64,
    pub remote_sha: Option<String>,
    pub update_available: bool,
    pub commits: Vec<CommitInfo>,
    pub error: Option<String>,
    pub empty_repo: bool,
    pub repo_url: String,
    pub branch: String,
    pub default_branch: Option<String>,
}

fn now_unix() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0)
}

fn local_base_dir() -> PathBuf {
    let base = std::env::var_os("LOCALAPPDATA")
        .or_else(|| std::env::var_os("APPDATA"))
        .map(PathBuf::from)
        .unwrap_or_else(std::env::temp_dir);
    base.join("GlupyPS")
}

pub(crate) fn managed_source_dir() -> PathBuf {
    local_base_dir().join("source")
}

pub(crate) fn managed_server_dir() -> PathBuf {
    local_base_dir().join("server")
}

fn dotnet_dir() -> PathBuf {
    local_base_dir().join("dotnet")
}

fn staging_dir() -> PathBuf {
    local_base_dir().join("build-staging")
}

fn has_project(dir: &Path) -> bool {
    dir.join(SERVER_PROJECT).is_file()
}

fn hidden_command(program: impl AsRef<std::ffi::OsStr>) -> Command {
    let mut cmd = Command::new(program);
    #[cfg(windows)]
    cmd.creation_flags(CREATE_NO_WINDOW);
    cmd
}

fn run_output(program: &Path, args: &[&str]) -> Option<std::process::Output> {
    hidden_command(program).args(args).output().ok()
}

fn find_project_root() -> Option<PathBuf> {
    let mut starts = Vec::new();
    if let Ok(cwd) = std::env::current_dir() {
        starts.push(cwd);
    }
    if let Ok(exe) = std::env::current_exe() {
        if let Some(parent) = exe.parent() {
            starts.push(parent.to_path_buf());
        }
    }
    if let Some(server_dir) = resolve_server_dir() {
        starts.push(server_dir);
    }

    for start in starts {
        for ancestor in start.ancestors() {
            if has_project(ancestor) {
                return Some(ancestor.to_path_buf());
            }
        }
    }
    None
}

pub(crate) fn effective_source_root(settings: &GlupySettings) -> Option<PathBuf> {
    if !settings.source_dir.trim().is_empty() {
        let configured = PathBuf::from(settings.source_dir.trim());
        if has_project(&configured) {
            return Some(configured);
        }
    }
    if let Some(local) = find_project_root() {
        return Some(local);
    }
    let managed = managed_source_dir();
    if has_project(&managed) {
        return Some(managed);
    }
    None
}

pub(crate) fn read_commit_marker(dir: &Path) -> String {
    fs::read_to_string(dir.join(COMMIT_MARKER))
        .unwrap_or_default()
        .trim()
        .to_string()
}

fn dotnet_candidates() -> Vec<PathBuf> {
    let mut candidates = Vec::new();
    candidates.push(dotnet_dir().join(if cfg!(windows) { "dotnet.exe" } else { "dotnet" }));
    candidates.push(PathBuf::from(r"C:\Program Files\dotnet\dotnet.exe"));
    candidates.push(PathBuf::from(r"C:\Program Files (x86)\dotnet\dotnet.exe"));
    candidates.push(PathBuf::from("dotnet"));
    candidates
}

pub(crate) fn find_dotnet() -> Option<PathBuf> {
    for candidate in dotnet_candidates() {
        if candidate.is_absolute() {
            if candidate.is_file() {
                return Some(candidate);
            }
        } else if run_output(&candidate, &["--version"]).is_some() {
            return Some(candidate);
        }
    }
    None
}

fn dotnet_has_sdk8(dotnet: &Path) -> bool {
    let Some(output) = run_output(dotnet, &["--list-sdks"]) else {
        return false;
    };
    if !output.status.success() {
        return false;
    }
    String::from_utf8_lossy(&output.stdout)
        .lines()
        .filter_map(|line| line.split_whitespace().next())
        .any(|version| version.starts_with("8."))
}

fn ensure_dotnet8(state: &ServerState) -> Result<PathBuf, String> {
    for candidate in dotnet_candidates() {
        if dotnet_has_sdk8(&candidate) {
            state.push_log(format!("[gm-tools] .NET 8 SDK encontrado: {}", candidate.display()));
            return Ok(candidate);
        }
    }

    let message = "No se encontró .NET 8 SDK. Descargando una copia privada (no requiere instalar .NET en el sistema)…";
    state.push_log(format!("[gm-tools] {message}"));
    state.set_build_status(message);

    let tools_dir = local_base_dir().join("tools");
    fs::create_dir_all(&tools_dir).map_err(|e| format!("No se pudo crear {}: {e}", tools_dir.display()))?;
    let script = tools_dir.join("dotnet-install.ps1");
    if !script.is_file() {
        download_file("https://dot.net/v1/dotnet-install.ps1", &script, &state.logs)?;
    }

    let install_dir = dotnet_dir();
    fs::create_dir_all(&install_dir).map_err(|e| format!("No se pudo crear {}: {e}", install_dir.display()))?;
    let mut cmd = hidden_command("powershell.exe");
    cmd.args(["-NoProfile", "-ExecutionPolicy", "Bypass", "-File"])
        .arg(&script)
        .args(["-Channel", DOTNET_CHANNEL, "-Quality", "GA", "-Architecture", "x64", "-InstallDir"])
        .arg(&install_dir)
        .arg("-NoPath")
        .env("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
        .env("DOTNET_NOLOGO", "1");
    run_logged(cmd, &state.logs)?;

    let private = install_dir.join(if cfg!(windows) { "dotnet.exe" } else { "dotnet" });
    if dotnet_has_sdk8(&private) {
        state.push_log(format!("[gm-tools] .NET 8 SDK privado listo en {}", private.display()));
        return Ok(private);
    }

    // En plataformas donde el instalador use otro nombre/ruta, comprobamos también el nombre simple.
    if dotnet_has_sdk8(Path::new("dotnet")) {
        return Ok(PathBuf::from("dotnet"));
    }
    Err(format!(
        "Se intentó instalar .NET 8 SDK en {}, pero no se encontró un SDK válido.",
        install_dir.display()
    ))
}

fn push_line(logs: &Arc<Mutex<VecDeque<String>>>, line: impl Into<String>) {
    if let Ok(mut buffer) = logs.lock() {
        if buffer.len() >= super::MAX_LOG_LINES {
            buffer.pop_front();
        }
        buffer.push_back(line.into());
    }
}

fn run_logged(mut cmd: Command, logs: &Arc<Mutex<VecDeque<String>>>) -> Result<(), String> {
    cmd.stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());
    #[cfg(windows)]
    cmd.creation_flags(CREATE_NO_WINDOW);

    let mut child = cmd
        .spawn()
        .map_err(|e| format!("No se pudo iniciar el proceso: {e}"))?;

    let stdout_handle = child.stdout.take().map(|stdout| {
        let logs = logs.clone();
        thread::spawn(move || {
            for line in BufReader::new(stdout).lines().map_while(Result::ok) {
                if !line.trim().is_empty() {
                    push_line(&logs, line);
                }
            }
        })
    });
    let stderr_handle = child.stderr.take().map(|stderr| {
        let logs = logs.clone();
        thread::spawn(move || {
            for line in BufReader::new(stderr).lines().map_while(Result::ok) {
                if !line.trim().is_empty() {
                    push_line(&logs, format!("[ERR] {line}"));
                }
            }
        })
    });

    let status = child
        .wait()
        .map_err(|e| format!("No se pudo esperar al proceso: {e}"))?;
    if let Some(handle) = stdout_handle {
        let _ = handle.join();
    }
    if let Some(handle) = stderr_handle {
        let _ = handle.join();
    }

    if status.success() {
        Ok(())
    } else {
        Err(format!(
            "El proceso terminó con código {:?}. Revisa la consola para ver el detalle.",
            status.code()
        ))
    }
}

fn blocking_client(timeout: Duration) -> Result<Client, String> {
    Client::builder()
        .user_agent("GlupyPS-GM-Tools")
        .timeout(timeout)
        .build()
        .map_err(|e| format!("No se pudo preparar la conexión HTTP: {e}"))
}

fn download_file(
    url: &str,
    destination: &Path,
    logs: &Arc<Mutex<VecDeque<String>>>,
) -> Result<(), String> {
    push_line(logs, format!("[gm-tools] Descargando {url} …"));
    let client = blocking_client(Duration::from_secs(900))?;
    let mut response = client
        .get(url)
        .send()
        .map_err(|e| format!("No se pudo descargar {url}: {e}"))?;
    if !response.status().is_success() {
        return Err(format!("La descarga de {url} devolvió HTTP {}.", response.status().as_u16()));
    }
    let expected = response.content_length();
    if let Some(parent) = destination.parent() {
        fs::create_dir_all(parent)
            .map_err(|e| format!("No se pudo crear {}: {e}", parent.display()))?;
    }
    let mut file = fs::File::create(destination)
        .map_err(|e| format!("No se pudo crear {}: {e}", destination.display()))?;
    std::io::copy(&mut response, &mut file)
        .map_err(|e| format!("No se pudo guardar {}: {e}", destination.display()))?;
    let size = expected
        .map(|n| format!("{n} bytes"))
        .unwrap_or_else(|| "tamaño desconocido".to_string());
    push_line(
        logs,
        format!("[gm-tools] Descarga completada: {} ({size})", destination.display()),
    );
    Ok(())
}

fn github_slug(repo_url: &str) -> Option<String> {
    let cleaned = repo_url.trim().trim_end_matches('/').trim_end_matches(".git");
    let rest = cleaned.split("github.com").nth(1)?.trim_start_matches([':', '/']);
    let mut parts = rest.split('/');
    Some(format!("{}/{}", parts.next()?, parts.next()?))
}

fn effective_repo_url(settings: &GlupySettings) -> String {
    let configured = settings.repo_url.trim();
    if configured.is_empty() {
        DEFAULT_REPO_URL.to_string()
    } else {
        configured.to_string()
    }
}

fn effective_branch(settings: &GlupySettings) -> String {
    let configured = settings.branch.trim();
    if configured.is_empty() {
        DEFAULT_BRANCH.to_string()
    } else {
        configured.to_string()
    }
}

fn github_get(client: &Client, url: &str) -> Result<(u16, Value, Option<String>), String> {
    let response = client
        .get(url)
        .header("Accept", "application/vnd.github+json")
        .send()
        .map_err(|e| format!("No se pudo consultar GitHub: {e}"))?;
    let status = response.status().as_u16();
    let text = response.text().unwrap_or_default();
    let value: Value = serde_json::from_str(&text).unwrap_or(Value::Null);
    let message = value
        .get("message")
        .and_then(|v| v.as_str())
        .map(|s| s.to_string());
    Ok((status, value, message))
}

fn github_error(status: u16, message: Option<String>) -> String {
    match message {
        Some(message) if !message.is_empty() => {
            format!("GitHub respondió HTTP {status}: {message}")
        }
        _ => format!("GitHub respondió HTTP {status}."),
    }
}

fn commits_url(slug: &str, branch: &str) -> String {
    let mut url = Url::parse(&format!("https://api.github.com/repos/{slug}/commits"))
        .expect("URL de commits de GitHub válida");
    url.query_pairs_mut()
        .append_pair("sha", branch)
        .append_pair("per_page", "15");
    url.to_string()
}

fn parse_commit(value: &Value) -> CommitInfo {
    let sha = value["sha"].as_str().unwrap_or("").to_string();
    let message = value["commit"]["message"]
        .as_str()
        .unwrap_or("")
        .lines()
        .next()
        .unwrap_or("")
        .to_string();
    let author = value["commit"]["author"]["name"]
        .as_str()
        .or_else(|| value["author"]["login"].as_str())
        .unwrap_or("")
        .to_string();
    let date = value["commit"]["author"]["date"]
        .as_str()
        .unwrap_or("")
        .to_string();
    CommitInfo {
        sha,
        message,
        author,
        date,
    }
}

fn fetch_update_info(settings: &GlupySettings) -> UpdateInfo {
    let repo_url = effective_repo_url(settings);
    let mut info = UpdateInfo {
        checked_at: now_unix(),
        repo_url: repo_url.clone(),
        branch: effective_branch(settings),
        ..Default::default()
    };

    let client = match blocking_client(Duration::from_secs(20)) {
        Ok(client) => client,
        Err(error) => {
            info.error = Some(error);
            return info;
        }
    };
    let Some(slug) = github_slug(&repo_url) else {
        info.error = Some("La URL del repositorio no apunta a GitHub.".to_string());
        return info;
    };

    let (status, repo, message) = match github_get(&client, &format!("https://api.github.com/repos/{slug}")) {
        Ok(result) => result,
        Err(error) => {
            info.error = Some(error);
            return info;
        }
    };
    if status == 404 {
        info.error = Some("Repositorio no encontrado (404). ¿Es privado o todavía no existe?".into());
        return info;
    }
    if status != 200 {
        info.error = Some(github_error(status, message));
        return info;
    }

    let default_branch = repo["default_branch"]
        .as_str()
        .unwrap_or(DEFAULT_BRANCH)
        .to_string();
    info.default_branch = Some(default_branch.clone());

    let mut branch = if info.branch.trim().is_empty() {
        default_branch.clone()
    } else {
        info.branch.trim().to_string()
    };
    info.branch = branch.clone();

    let (mut status, mut value, mut message) = match github_get(&client, &commits_url(&slug, &branch)) {
        Ok(result) => result,
        Err(error) => {
            info.error = Some(error);
            return info;
        }
    };

    // Si la rama configurada no existe, intentamos la rama por defecto del repositorio.
    if status == 404 && branch != default_branch {
        branch = default_branch.clone();
        info.branch = branch.clone();
        match github_get(&client, &commits_url(&slug, &branch)) {
            Ok((retry_status, retry_value, retry_message)) => {
                status = retry_status;
                value = retry_value;
                message = retry_message;
            }
            Err(error) => {
                info.error = Some(error);
                return info;
            }
        }
    }

    // GitHub responde 409 mientras el repositorio no tiene ningún commit.
    if status == 409 {
        info.empty_repo = true;
        return info;
    }
    if status != 200 {
        info.error = Some(github_error(status, message));
        return info;
    }

    let commits: Vec<CommitInfo> = value
        .as_array()
        .map(|items| items.iter().map(parse_commit).collect())
        .unwrap_or_default();
    if commits.is_empty() {
        info.empty_repo = true;
        return info;
    }

    info.remote_sha = commits.first().map(|commit| commit.sha.clone());
    info.commits = commits;

    let server_dir = resolve_server_dir();
    let installed = server_dir
        .as_ref()
        .map(|dir| {
            dir.join("GlupyPS.Server.exe").is_file() || dir.join("GlupyPS.Server.dll").is_file()
        })
        .unwrap_or(false);
    let local_commit = server_dir
        .as_ref()
        .map(|dir| read_commit_marker(dir))
        .unwrap_or_default();
    let remote_commit = info.remote_sha.clone().unwrap_or_default();
    info.update_available =
        !remote_commit.is_empty() && (!installed || local_commit != remote_commit);

    info
}

fn check_update_internal(state: &ServerState) -> UpdateInfo {
    let settings = load_settings();
    let info = fetch_update_info(&settings);
    if let Ok(mut current) = state.last_update.lock() {
        *current = info.clone();
    }
    info
}

pub(crate) fn last_update(state: &ServerState) -> UpdateInfo {
    state
        .last_update
        .lock()
        .map(|guard| guard.clone())
        .unwrap_or_default()
}

fn ps_escape(value: &Path) -> String {
    value.display().to_string().replace('\'', "''")
}

fn download_remote_source(
    settings: &GlupySettings,
    sha: &str,
    state: &ServerState,
) -> Result<PathBuf, String> {
    let Some(slug) = github_slug(&effective_repo_url(settings)) else {
        return Err("La URL del repositorio no apunta a GitHub.".to_string());
    };
    let url = format!("https://codeload.github.com/{slug}/zip/{sha}");
    let downloads = local_base_dir().join("downloads");
    fs::create_dir_all(&downloads).map_err(|e| format!("No se pudo crear {}: {e}", downloads.display()))?;
    let zip_path = downloads.join(format!("source-{sha}.zip"));
    download_file(&url, &zip_path, &state.logs)?;

    let extract_dir = local_base_dir().join("source-extract");
    let _ = fs::remove_dir_all(&extract_dir);
    fs::create_dir_all(&extract_dir)
        .map_err(|e| format!("No se pudo crear {}: {e}", extract_dir.display()))?;

    let script = format!(
        "Expand-Archive -LiteralPath '{}' -DestinationPath '{}' -Force",
        ps_escape(&zip_path),
        ps_escape(&extract_dir)
    );
    let mut cmd = hidden_cmd("powershell.exe");
    cmd.args(["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", &script]);
    run_logged(cmd, &state.logs)?;

    let mut project_root = None;
    let entries = fs::read_dir(&extract_dir)
        .map_err(|e| format!("No se pudo leer {}: {e}", extract_dir.display()))?;
    for entry in entries.flatten() {
        let path = entry.path();
        if path.is_dir() && has_project(&path) {
            project_root = Some(path);
            break;
        }
    }
    if project_root.is_none() && has_project(&extract_dir) {
        project_root = Some(extract_dir.clone());
    }
    let project_root = project_root.ok_or_else(|| {
        "El ZIP descargado no contiene src/GlupyPS.Server/GlupyPS.Server.csproj.".to_string()
    })?;

    let managed = managed_source_dir();
    if managed.exists() {
        fs::remove_dir_all(&managed)
            .map_err(|e| format!("No se pudo reemplazar {}: {e}", managed.display()))?;
    }
    if project_root == extract_dir {
        fs::create_dir_all(&managed)
            .map_err(|e| format!("No se pudo crear {}: {e}", managed.display()))?;
        for entry in fs::read_dir(&project_root)
            .map_err(|e| format!("No se pudo leer {}: {e}", project_root.display()))?
            .flatten()
        {
            fs::rename(entry.path(), managed.join(entry.file_name()))
                .map_err(|e| format!("No se pudo mover el código fuente: {e}"))?;
        }
    } else {
        fs::rename(&project_root, &managed)
            .map_err(|e| format!("No se pudo preparar el código fuente: {e}"))?;
    }
    let _ = fs::remove_dir_all(&extract_dir);
    fs::write(managed.join(COMMIT_MARKER), sha)
        .map_err(|e| format!("No se pudo guardar el commit del código fuente: {e}"))?;
    state.push_log(format!(
        "[gm-tools] Código fuente de {} listo en {}",
        &sha[..sha.len().min(7)],
        managed.display()
    ));
    Ok(managed)
}

fn copy_dir_contents(from: &Path, to: &Path) -> std::io::Result<()> {
    fs::create_dir_all(to)?;
    for entry in fs::read_dir(from)? {
        let entry = entry?;
        let target = to.join(entry.file_name());
        if entry.file_type()?.is_dir() {
            copy_dir_contents(&entry.path(), &target)?;
        } else {
            fs::copy(entry.path(), target)?;
        }
    }
    Ok(())
}

pub(crate) fn ensure_design_dbs(server_dir: &Path, state: &ServerState) -> Result<(), String> {
    let dbs_dir = server_dir.join("design_dbs");
    if dbs_dir.join("common_v1.db").is_file() {
        return Ok(());
    }

    if let Some(legacy) = super::detect_legacy_server_dir() {
        let legacy_dbs = legacy.join("design_dbs");
        if legacy_dbs.join("common_v1.db").is_file() {
            state.push_log(format!(
                "[gm-tools] Copiando design_dbs desde {} …",
                legacy_dbs.display()
            ));
            copy_dir_contents(&legacy_dbs, &dbs_dir)
                .map_err(|e| format!("No se pudo copiar design_dbs: {e}"))?;
            if dbs_dir.join("common_v1.db").is_file() {
                return Ok(());
            }
        }
    }

    let settings = load_settings();
    let repo = effective_repo_url(&settings);
    let slug = github_slug(&repo).unwrap_or_else(|| "jhon1466/glupy-ps".to_string());
    let url = format!("https://github.com/{slug}/releases/latest/download/design_dbs.zip");

    let msg = "Descargando datos del juego (design_dbs.zip, ~58 MB)…";
    state.push_log(format!("[gm-tools] {msg}"));
    state.set_build_status(msg);

    let tmp_zip = local_base_dir().join("tools").join("design_dbs.zip");
    download_file(&url, &tmp_zip, &state.logs)?;

    fs::create_dir_all(&dbs_dir)
        .map_err(|e| format!("No se pudo crear {}: {e}", dbs_dir.display()))?;
    let mut cmd = hidden_command("powershell.exe");
    cmd.args([
        "-NoProfile",
        "-ExecutionPolicy",
        "Bypass",
        "-Command",
        &format!(
            "Expand-Archive -LiteralPath '{}' -DestinationPath '{}' -Force",
            ps_escape(&tmp_zip),
            ps_escape(&dbs_dir)
        ),
    ]);
    run_logged(cmd, &state.logs)?;
    let _ = fs::remove_file(&tmp_zip);
    state.set_build_status("");

    if !dbs_dir.join("common_v1.db").is_file() {
        return Err("design_dbs.zip se extrajo pero falta common_v1.db.".to_string());
    }
    state.push_log("[gm-tools] design_dbs instalado correctamente (88 tablas).".to_string());
    Ok(())
}

fn seed_server_data(source: &Path, destination: &Path, state: &ServerState) {
    if destination.join("appsettings.json").is_file() {
        return;
    }
    // Preferimos los datos de una instalación existente (por ejemplo la carpeta
    // server/ antigua del repositorio) para conservar game.db, design_dbs, etc.
    let source_server = match super::detect_legacy_server_dir() {
        Some(legacy) => legacy,
        None => {
            let bundled = source.join("server");
            if bundled.is_dir() {
                bundled
            } else {
                return;
            }
        }
    };
    if !source_server.is_dir() {
        return;
    }
    let _ = fs::create_dir_all(destination);
    let mut copied = false;
    for file in [
        "appsettings.json",
        "appsettings.Development.json",
        "game.db",
        "game.db-shm",
        "game.db-wal",
        "site.pfx",
    ] {
        let from = source_server.join(file);
        if from.is_file() {
            let _ = fs::copy(&from, destination.join(file));
            copied = true;
        }
    }
    for dir in ["design_dbs", "keys", "cache"] {
        let from = source_server.join(dir);
        if from.is_dir() {
            let _ = copy_dir_contents(&from, &destination.join(dir));
            copied = true;
        }
    }
    if copied {
        state.push_log(format!(
            "[gm-tools] Datos iniciales migrados a AppData desde {}",
            source_server.display()
        ));
    }
}

fn install_publish(
    staging: &Path,
    source: &Path,
    destination: &Path,
    commit: &str,
    state: &ServerState,
) -> Result<(), String> {
    fs::create_dir_all(destination)
        .map_err(|e| format!("No se pudo crear {}: {e}", destination.display()))?;
    // El panel web de administración fue eliminado; retiramos restos de versiones anteriores.
    let obsolete_wwwroot = destination.join("wwwroot");
    if obsolete_wwwroot.is_dir() {
        let _ = fs::remove_dir_all(&obsolete_wwwroot);
    }
    seed_server_data(source, destination, state);
    let appsettings = fs::read(destination.join("appsettings.json")).ok();

    copy_dir_contents(staging, destination)
        .map_err(|e| format!("No se pudo copiar la compilación a {}: {e}", destination.display()))?;
    if let Some(bytes) = appsettings {
        fs::write(destination.join("appsettings.json"), bytes)
            .map_err(|e| format!("No se pudo conservar appsettings.json: {e}"))?;
    }
    ensure_design_dbs(destination, state)?;
    fs::write(destination.join(COMMIT_MARKER), commit)
        .map_err(|e| format!("No se pudo guardar el commit instalado: {e}"))?;
    Ok(())
}

fn build_internal(state: &ServerState, from_remote: bool) -> Result<String, String> {
    if state.busy.swap(true, Ordering::SeqCst) {
        return Err("Ya hay una compilación o actualización en curso.".to_string());
    }

    let result = (|| -> Result<String, String> {
        let settings = load_settings();
        let mut built_commit = "local".to_string();
        let source;

        if from_remote {
            state.set_build_status("Buscando la última versión en GitHub…");
            let info = check_update_internal(state);
            if let Some(error) = info.error {
                return Err(error);
            }
            if info.empty_repo {
                return Err("El repositorio todavía no tiene commits; aún no hay nada que descargar.".into());
            }
            let sha = info
                .remote_sha
                .ok_or_else(|| "No se pudo obtener el último commit del repositorio.".to_string())?;
            if !info.update_available {
                state.set_build_status("Ya estás en la última versión.");
                return Ok("Ya estás en la última versión.".to_string());
            }
            state.set_build_status("Descargando código fuente de GitHub…");
            source = download_remote_source(&settings, &sha, state)?;
            built_commit = sha;
        } else {
            source = match effective_source_root(&settings) {
                Some(root) => root,
                None => {
                    state.set_build_status("No hay código local; consultando GitHub…");
                    let info = check_update_internal(state);
                    if let Some(error) = info.error {
                        return Err(error);
                    }
                    if info.empty_repo {
                        return Err("No hay código fuente local y el repositorio todavía está vacío.".into());
                    }
                    let sha = info
                        .remote_sha
                        .ok_or_else(|| "No se pudo obtener el último commit del repositorio.".to_string())?;
                    let downloaded = download_remote_source(&settings, &sha, state)?;
                    built_commit = sha;
                    downloaded
                }
            };
        }

        if !has_project(&source) {
            return Err(format!(
                "No se encontró {} dentro de {}.",
                SERVER_PROJECT,
                source.display()
            ));
        }
        if built_commit == "local" {
            let marker = read_commit_marker(&source);
            if !marker.is_empty() && marker != "local" {
                built_commit = marker;
            }
        }

        let dotnet = ensure_dotnet8(state)?;
        state.set_build_status("Compilando el servidor (puede tardar unos minutos)…");
        state.push_log(format!(
            "[gm-tools] dotnet publish desde {} ({})",
            source.display(),
            dotnet.display()
        ));

        let staging = staging_dir();
        let _ = fs::remove_dir_all(&staging);
        fs::create_dir_all(&staging)
            .map_err(|e| format!("No se pudo crear {}: {e}", staging.display()))?;
        let project = source.join(SERVER_PROJECT);
        let mut cmd = hidden_command(&dotnet);
        cmd.current_dir(&source)
            .arg("publish")
            .arg(&project)
            .args([
                "-c",
                "Release",
                "-r",
                "win-x64",
                "--self-contained",
                "true",
                "-nologo",
                "-p:GlupyDeployOnBuild=false",
                "-o",
            ])
            .arg(&staging)
            .env("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
            .env("DOTNET_NOLOGO", "1");
        if let Err(error) = run_logged(cmd, &state.logs) {
            let _ = fs::remove_dir_all(&staging);
            return Err(format!("La compilación falló: {error}"));
        }

        if !staging.join("GlupyPS.Server.exe").is_file() {
            let _ = fs::remove_dir_all(&staging);
            return Err("La compilación terminó pero no se generó GlupyPS.Server.exe.".to_string());
        }

        // El servidor siempre se publica e instala en AppData Local.
        let destination = managed_server_dir();
        let was_running = state.is_managed_running() || is_port_open(5000);
        if was_running {
            state.set_build_status("Deteniendo el servidor para instalar la nueva compilación…");
            let _ = stop_server_process(state);
        }

        let install_result = install_publish(&staging, &source, &destination, &built_commit, state);
        let _ = fs::remove_dir_all(&staging);
        if let Err(error) = install_result {
            if was_running {
                let _ = start_server_process(state);
            }
            return Err(error);
        }

        state.push_log(format!(
            "[gm-tools] Servidor instalado en {} (commit {})",
            destination.display(),
            built_commit
        ));

        let mut restart_note = String::new();
        if was_running {
            state.set_build_status("Reiniciando el servidor…");
            match start_server_process(state) {
                Ok(_) => restart_note = " El servidor se reinició.".to_string(),
                Err(error) => {
                    state.push_log(format!("[gm-tools] No se pudo reiniciar el servidor: {error}"));
                    restart_note = format!(" No se pudo reiniciar automáticamente: {error}");
                }
            }
        }

        state.set_build_status("Servidor compilado e instalado.");
        Ok(format!(
            "Servidor compilado e instalado en {} (commit {}).{}",
            destination.display(),
            built_commit,
            restart_note
        ))
    })();

    state.busy.store(false, Ordering::SeqCst);
    match &result {
        Ok(message) => state.push_log(format!("[gm-tools] {message}")),
        Err(error) => {
            state.set_build_status(format!("Error: {error}"));
            state.push_log(format!("[gm-tools] Error de compilación: {error}"));
        }
    }
    result
}

#[tauri::command]
pub async fn check_server_update(state: State<'_, ServerState>) -> Result<UpdateInfo, String> {
    let state = state.inner().clone();
    tauri::async_runtime::spawn_blocking(move || check_update_internal(&state))
        .await
        .map_err(|e| format!("No se pudo comprobar GitHub: {e}"))
}

#[tauri::command]
pub async fn build_server(
    state: State<'_, ServerState>,
    from_remote: Option<bool>,
) -> Result<String, String> {
    let state = state.inner().clone();
    tauri::async_runtime::spawn_blocking(move || build_internal(&state, from_remote.unwrap_or(false)))
        .await
        .map_err(|e| format!("La compilación se interrumpió: {e}"))?
}
