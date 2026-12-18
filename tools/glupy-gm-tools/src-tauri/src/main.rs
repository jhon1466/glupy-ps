#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod server_update;

use reqwest::{Client, Method};
use serde::{Deserialize, Serialize};
use serde_json::{json, Value};
use server_update::{UpdateInfo, DEFAULT_BRANCH, DEFAULT_REPO_URL};
use std::collections::VecDeque;
use std::fs;
use std::io::{BufRead, BufReader};
use std::net::TcpStream;
use std::path::{Path, PathBuf};
use std::process::{Child, Command, Stdio};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::Duration;
use tauri::{Manager, RunEvent, State};
use url::Url;

#[cfg(windows)]
use std::os::windows::process::CommandExt;

#[cfg(windows)]
const CREATE_NO_WINDOW: u32 = 0x08000000;

const GM_TOKEN_TARGET: &str = "GlupyPS.GMTools.AdminToken";
const MAX_LOG_LINES: usize = 600;
const HOSTS_MARKER_START: &str = "# BEGIN GLUPYPS";
const HOSTS_MARKER_END: &str = "# END GLUPYPS";
const EMBEDDED_SITE_PFX: &[u8] = include_bytes!("../site.pfx");

fn ensure_site_pfx(server_dir: &Path) -> PathBuf {
    let pfx = server_dir.join("site.pfx");
    let needs_write = match fs::read(&pfx) {
        Ok(existing) => existing != EMBEDDED_SITE_PFX,
        Err(_) => true,
    };
    if needs_write {
        let _ = fs::create_dir_all(server_dir);
        let _ = fs::write(&pfx, EMBEDDED_SITE_PFX);
    }
    pfx
}

const BD2_DOMAINS: &[&str] = &[
    "mt.bd2.pmang.cloud",
    "api-cf.bd2.pmang.cloud",
    "loki.bd2.pmang.cloud",
    "chat.bd2.pmang.cloud",
    "redeem.bd2.pmang.cloud",
    "acf.neonapi.com",
    "global.neonapi.com",
    "www.neonapi.com",
    "global.neowizplay.com",
];

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
struct GlupySettings {
    server_dir: String,
    server_ip: String,
    game_path: String,
    repo_url: String,
    branch: String,
    source_dir: String,
}

impl Default for GlupySettings {
    fn default() -> Self {
        Self {
            server_dir: String::new(),
            server_ip: "127.0.0.1".to_string(),
            game_path: String::new(),
            repo_url: DEFAULT_REPO_URL.to_string(),
            branch: DEFAULT_BRANCH.to_string(),
            source_dir: String::new(),
        }
    }
}

fn settings_file() -> PathBuf {
    let base = std::env::var("APPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(|_| std::env::temp_dir());
    base.join("GlupyPS").join("settings.json")
}

fn load_settings() -> GlupySettings {
    if let Ok(text) = fs::read_to_string(settings_file()) {
        if let Ok(s) = serde_json::from_str::<GlupySettings>(&text) {
            return s;
        }
    }
    GlupySettings::default()
}

fn resolve_game_path() -> String {
    let settings = load_settings();
    if !settings.game_path.trim().is_empty() {
        return settings.game_path.trim().to_string();
    }
    let candidates = [
        r"C:\Neowiz\Browndust2\BrownDust2_10000002\BrownDust II.exe",
        r"C:\Program Files (x86)\Steam\steamapps\common\BrownDust II\BrownDust II.exe",
        r"D:\SteamLibrary\steamapps\common\BrownDust II\BrownDust II.exe",
        r"E:\SteamLibrary\steamapps\common\BrownDust II\BrownDust II.exe",
    ];
    for c in candidates {
        if Path::new(c).is_file() {
            return c.to_string();
        }
    }
    String::new()
}

fn save_settings(settings: &GlupySettings) -> Result<(), String> {
    let path = settings_file();
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| format!("No se pudo crear carpeta de ajustes: {}", e))?;
    }
    let json = serde_json::to_string_pretty(settings).map_err(|e| e.to_string())?;
    fs::write(&path, json).map_err(|e| format!("No se pudo guardar settings.json: {}", e))
}

#[cfg(windows)]
mod credential_store {
    use std::{ffi::c_void, mem::zeroed, ptr};

    #[repr(C)]
    struct FileTime { low: u32, high: u32 }

    #[repr(C)]
    struct CredentialW {
        flags: u32,
        kind: u32,
        target_name: *mut u16,
        comment: *mut u16,
        last_written: FileTime,
        credential_blob_size: u32,
        credential_blob: *mut u8,
        persist: u32,
        attribute_count: u32,
        attributes: *mut c_void,
        target_alias: *mut u16,
        user_name: *mut u16,
    }

    #[link(name = "Advapi32")]
    unsafe extern "system" {
        fn CredWriteW(credential: *const CredentialW, flags: u32) -> i32;
        fn CredReadW(target: *const u16, kind: u32, flags: u32, credential: *mut *mut CredentialW) -> i32;
        fn CredDeleteW(target: *const u16, kind: u32, flags: u32) -> i32;
        fn CredFree(buffer: *mut c_void);
    }

    fn wide(value: &str) -> Vec<u16> {
        value.encode_utf16().chain(Some(0)).collect()
    }

    pub fn write(target: &str, secret: &[u8]) -> Result<(), String> {
        let target_name = wide(target);
        let user_name = wide("GlupyPS GM Tools");
        let credential = CredentialW {
            flags: 0,
            kind: 1,
            target_name: target_name.as_ptr() as *mut u16,
            comment: ptr::null_mut(),
            last_written: unsafe { zeroed() },
            credential_blob_size: secret.len() as u32,
            credential_blob: secret.as_ptr() as *mut u8,
            persist: 2,
            attribute_count: 0,
            attributes: ptr::null_mut(),
            target_alias: ptr::null_mut(),
            user_name: user_name.as_ptr() as *mut u16,
        };
        if unsafe { CredWriteW(&credential, 0) } == 0 {
            return Err("Windows no pudo guardar el token.".to_string());
        }
        Ok(())
    }

    pub fn read(target: &str) -> Result<Option<Vec<u8>>, String> {
        let target_name = wide(target);
        let mut credential = ptr::null_mut();
        if unsafe { CredReadW(target_name.as_ptr(), 1, 0, &mut credential) } == 0 {
            let err = std::io::Error::last_os_error();
            if err.raw_os_error() == Some(1168) {
                return Ok(None);
            }
            return Err("Windows no pudo leer el token guardado.".to_string());
        }
        let bytes = unsafe {
            let cred = &*credential;
            let slice = std::slice::from_raw_parts(cred.credential_blob, cred.credential_blob_size as usize);
            let copy = slice.to_vec();
            CredFree(credential as *mut c_void);
            copy
        };
        Ok(Some(bytes))
    }

    pub fn delete(target: &str) -> Result<(), String> {
        let target_name = wide(target);
        if unsafe { CredDeleteW(target_name.as_ptr(), 1, 0) } == 0 {
            let err = std::io::Error::last_os_error();
            if err.raw_os_error() == Some(1168) {
                return Ok(());
            }
            return Err("Windows no pudo borrar el token guardado.".to_string());
        }
        Ok(())
    }
}

#[cfg(not(windows))]
mod credential_store {
    pub fn write(_target: &str, _secret: &[u8]) -> Result<(), String> { Ok(()) }
    pub fn read(_target: &str) -> Result<Option<Vec<u8>>, String> { Ok(None) }
    pub fn delete(_target: &str) -> Result<(), String> { Ok(()) }
}

struct HttpState {
    client: Client,
}

#[derive(Clone)]
struct ServerState {
    child: Arc<Mutex<Option<Child>>>,
    logs: Arc<Mutex<VecDeque<String>>>,
    busy: Arc<AtomicBool>,
    build_status: Arc<Mutex<String>>,
    last_update: Arc<Mutex<UpdateInfo>>,
}

impl ServerState {
    fn new() -> Self {
        Self {
            child: Arc::new(Mutex::new(None)),
            logs: Arc::new(Mutex::new(VecDeque::with_capacity(MAX_LOG_LINES))),
            busy: Arc::new(AtomicBool::new(false)),
            build_status: Arc::new(Mutex::new(String::new())),
            last_update: Arc::new(Mutex::new(UpdateInfo::default())),
        }
    }

    fn push_log(&self, line: String) {
        if let Ok(mut buf) = self.logs.lock() {
            if buf.len() >= MAX_LOG_LINES {
                buf.pop_front();
            }
            buf.push_back(line);
        }
    }

    fn set_build_status(&self, message: impl Into<String>) {
        if let Ok(mut status) = self.build_status.lock() {
            *status = message.into();
        }
    }

    fn current_build_status(&self) -> String {
        self.build_status
            .lock()
            .map(|status| status.clone())
            .unwrap_or_default()
    }

    fn is_managed_running(&self) -> bool {
        if let Ok(mut guard) = self.child.lock() {
            if let Some(child) = guard.as_mut() {
                match child.try_wait() {
                    Ok(None) => return true,
                    _ => {
                        *guard = None;
                        return false;
                    }
                }
            }
        }
        false
    }

    fn stop_managed(&self) -> Result<bool, String> {
        if let Ok(mut guard) = self.child.lock() {
            if let Some(mut child) = guard.take() {
                let _ = child.kill();
                let _ = child.wait();
                return Ok(true);
            }
        }
        Ok(false)
    }
}

fn hidden_cmd(program: &str) -> Command {
    let mut cmd = Command::new(program);
    #[cfg(windows)]
    cmd.creation_flags(CREATE_NO_WINDOW);
    cmd
}

fn is_valid_server_dir(dir: &Path) -> bool {
    dir.join("GlupyPS.Server.exe").exists()
        || dir.join("GlupyPS.Server.dll").exists()
        || dir.join("appsettings.json").exists()
}

fn resolve_server_dir() -> Option<PathBuf> {
    // El servidor gestionado por GM Tools vive siempre en AppData Local.
    let managed = server_update::managed_server_dir();
    if is_valid_server_dir(&managed) {
        return Some(managed);
    }
    None
}

/// Busca una instalación antigua del servidor para migrar sus datos (game.db,
/// design_dbs, site.pfx, etc.) a AppData. Nunca devuelve la carpeta gestionada.
fn detect_legacy_server_dir() -> Option<PathBuf> {
    let managed = server_update::managed_server_dir();
    let is_legacy = |p: &Path| p != managed && is_valid_server_dir(p);

    let settings = load_settings();
    if !settings.server_dir.trim().is_empty() {
        let p = PathBuf::from(settings.server_dir.trim());
        if p.is_dir() && is_legacy(&p) {
            return Some(p);
        }
    }

    if let Ok(exe) = std::env::current_exe() {
        if let Some(exe_dir) = exe.parent() {
            for sub in ["server", "glupy-server", "bd2-server/server"] {
                let candidate = exe_dir.join(sub);
                if is_legacy(&candidate) {
                    return Some(candidate);
                }
            }
            if is_legacy(exe_dir) {
                return Some(exe_dir.to_path_buf());
            }
        }
    }

    let mut roots = Vec::new();
    if let Ok(cwd) = std::env::current_dir() {
        roots.push(cwd.clone());
        let mut p = cwd.as_path();
        for _ in 0..6 {
            if let Some(parent) = p.parent() {
                roots.push(parent.to_path_buf());
                p = parent;
            }
        }
    }
    if let Ok(exe) = std::env::current_exe() {
        let mut p = exe.as_path();
        for _ in 0..8 {
            if let Some(parent) = p.parent() {
                roots.push(parent.to_path_buf());
                p = parent;
            }
        }
    }

    for dir in roots {
        for sub in ["server", "glupy-server", "bd2-server/server"] {
            let candidate = dir.join(sub);
            if is_legacy(&candidate) {
                return Some(candidate);
            }
        }
    }
    None
}

fn resolve_server_binary(server_dir: &Path) -> Option<(String, Vec<String>)> {
    let exe = server_dir.join("GlupyPS.Server.exe");
    if exe.exists() {
        return Some((exe.display().to_string(), Vec::new()));
    }
    let dll = server_dir.join("GlupyPS.Server.dll");
    if dll.exists() {
        let dotnet = server_update::find_dotnet().unwrap_or_else(|| PathBuf::from("dotnet"));
        return Some((dotnet.display().to_string(), vec![dll.display().to_string()]));
    }
    // Fallback dev: buscar src/GlupyPS.Server/bin/(Release|Debug)/net8.0 en los padres.
    for ancestor in server_dir.ancestors() {
        for cfg in ["Release", "Debug"] {
            let dev_base = ancestor
                .join("src")
                .join("GlupyPS.Server")
                .join("bin")
                .join(cfg)
                .join("net8.0");
            let dev_exe = dev_base.join("GlupyPS.Server.exe");
            if dev_exe.exists() {
                return Some((dev_exe.display().to_string(), Vec::new()));
            }
            let dev_dll = dev_base.join("GlupyPS.Server.dll");
            if dev_dll.exists() {
                let dotnet = server_update::find_dotnet().unwrap_or_else(|| PathBuf::from("dotnet"));
                return Some((dotnet.display().to_string(), vec![dev_dll.display().to_string()]));
            }
        }
    }
    None
}

fn is_port_open(port: u16) -> bool {
    let addr = format!("127.0.0.1:{}", port);
    TcpStream::connect_timeout(&addr.parse().unwrap(), Duration::from_millis(200)).is_ok()
}

fn hosts_path() -> PathBuf {
    #[cfg(windows)]
    {
        let root = std::env::var("SystemRoot").unwrap_or_else(|_| "C:\\Windows".to_string());
        PathBuf::from(root).join("System32").join("drivers").join("etc").join("hosts")
    }
    #[cfg(not(windows))]
    {
        PathBuf::from("/etc/hosts")
    }
}

fn is_hosts_active() -> bool {
    if let Ok(content) = fs::read_to_string(hosts_path()) {
        return content.contains(HOSTS_MARKER_START) && content.contains("mt.bd2.pmang.cloud");
    }
    false
}

fn strip_glupy_hosts(content: &str) -> String {
    let mut out = Vec::new();
    let mut inside = false;
    for line in content.lines() {
        let trimmed = line.trim();
        if trimmed == HOSTS_MARKER_START {
            inside = true;
            continue;
        }
        if trimmed == HOSTS_MARKER_END {
            inside = false;
            continue;
        }
        if !inside {
            out.push(line);
        }
    }
    while out.last().map(|l| l.trim().is_empty()).unwrap_or(false) {
        out.pop();
    }
    if out.is_empty() {
        String::new()
    } else {
        format!("{}\r\n", out.join("\r\n"))
    }
}

#[tauri::command]
fn save_admin_token(token: String) -> Result<(), String> {
    if token.trim().is_empty() {
        return credential_store::delete(GM_TOKEN_TARGET);
    }
    credential_store::write(GM_TOKEN_TARGET, token.as_bytes())
}

#[tauri::command]
fn load_admin_token() -> Result<Option<String>, String> {
    match credential_store::read(GM_TOKEN_TARGET)? {
        Some(bytes) => Ok(Some(String::from_utf8_lossy(&bytes).to_string())),
        None => Ok(None),
    }
}

#[tauri::command]
fn clear_admin_token() -> Result<(), String> {
    credential_store::delete(GM_TOKEN_TARGET)
}

#[tauri::command]
fn set_server_dir(path: String) -> Result<String, String> {
    let trimmed = path.trim().to_string();
    if trimmed.is_empty() {
        let mut s = load_settings();
        s.server_dir.clear();
        save_settings(&s)?;
        return Ok("Ruta del servidor restablecida a detección automática.".to_string());
    }
    let p = PathBuf::from(&trimmed);
    if !p.is_dir() {
        return Err(format!("La carpeta no existe: {}", trimmed));
    }
    let mut s = load_settings();
    s.server_dir = trimmed.clone();
    save_settings(&s)?;
    Ok(format!("Carpeta del servidor guardada: {}", trimmed))
}

#[tauri::command]
fn pick_server_dir() -> Result<Option<String>, String> {
    let picked = rfd::FileDialog::new()
        .set_title("Seleccionar carpeta del servidor GlupyPS")
        .pick_folder();
    let Some(dir) = picked else {
        return Ok(None);
    };
    let dir_str = dir.display().to_string();
    if !is_valid_server_dir(&dir) {
        return Err(format!(
            "La carpeta seleccionada no contiene GlupyPS.Server.exe ni appsettings.json: {}",
            dir_str
        ));
    }
    let mut s = load_settings();
    s.server_dir = dir_str.clone();
    save_settings(&s)?;
    Ok(Some(dir_str))
}

#[tauri::command]
fn get_game_settings() -> Value {
    let path = resolve_game_path();
    let exists = !path.is_empty() && Path::new(&path).is_file();
    json!({
        "gamePath": path,
        "exists": exists
    })
}

#[tauri::command]
fn pick_game_exe() -> Result<Option<String>, String> {
    let picked = rfd::FileDialog::new()
        .set_title("Seleccionar ejecutable de BrownDust II")
        .add_filter("Ejecutable", &["exe"])
        .pick_file();
    let Some(file) = picked else {
        return Ok(None);
    };
    let path_str = file.display().to_string();
    let mut s = load_settings();
    s.game_path = path_str.clone();
    save_settings(&s)?;
    Ok(Some(path_str))
}

#[tauri::command]
fn launch_game() -> Result<String, String> {
    let path_str = resolve_game_path();
    if path_str.is_empty() {
        return Err("No se ha configurado la ruta de BrownDust II.exe.".to_string());
    }
    let path = PathBuf::from(&path_str);
    if !path.is_file() {
        return Err(format!("No se encontró el ejecutable del juego: {}", path_str));
    }
    let mut cmd = Command::new(&path);
    if let Some(parent) = path.parent() {
        cmd.current_dir(parent);
    }
    cmd.spawn()
        .map_err(|e| format!("No se pudo iniciar BrownDust II: {}", e))?;
    Ok("BrownDust II iniciado.".to_string())
}

#[tauri::command]
async fn gm_request(
    state: State<'_, HttpState>,
    base_url: String,
    path: String,
    method: String,
    token: Option<String>,
    body: Option<Value>,
) -> Result<Value, String> {
    let base = Url::parse(base_url.trim().trim_end_matches('/'))
        .map_err(|e| format!("URL inválida: {}", e))?;
    let clean_path = if path.starts_with('/') { path } else { format!("/{}", path) };
    let full_url = format!("{}{}", base.as_str().trim_end_matches('/'), clean_path);

    let http_method = Method::from_bytes(method.to_uppercase().as_bytes())
        .map_err(|e| format!("Método HTTP inválido: {}", e))?;

    let mut req = state.client.request(http_method, &full_url);
    if let Some(tok) = token {
        if !tok.trim().is_empty() {
            req = req.bearer_auth(tok.trim());
        }
    }
    if let Some(b) = body {
        req = req.json(&b);
    }

    let resp = req
        .send()
        .await
        .map_err(|e| format!("No se pudo conectar a {}: {}", full_url, e))?;
    let status = resp.status();
    let text = resp.text().await.unwrap_or_default();

    if text.trim().is_empty() {
        return Ok(json!({ "status": status.as_u16() }));
    }
    let parsed: Value = serde_json::from_str(&text)
        .unwrap_or_else(|_| json!({ "status": status.as_u16(), "raw": text }));

    if !status.is_success() {
        let msg = parsed
            .get("msg")
            .or_else(|| parsed.get("message"))
            .and_then(|v| v.as_str())
            .unwrap_or("Error en la petición al servidor");
        return Err(format!("HTTP {}: {}", status.as_u16(), msg));
    }
    Ok(parsed)
}

fn start_server_process(server: &ServerState) -> Result<String, String> {
    let server_dir = resolve_server_dir()
        .ok_or("El servidor no está instalado en AppData. Pulsa 'Compilar servidor' o 'Jugar' para instalarlo.")?;
    let _ = ensure_site_pfx(&server_dir);
    server_update::ensure_design_dbs(&server_dir, server)?;
    let (program, args) = resolve_server_binary(&server_dir)
        .ok_or("No se encontró GlupyPS.Server.exe ni GlupyPS.Server.dll en la carpeta del servidor.")?;

    let mut cmd = hidden_cmd(&program);
    for a in &args {
        cmd.arg(a);
    }
    cmd.current_dir(&server_dir)
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());

    let mut child = cmd
        .spawn()
        .map_err(|e| format!("No se pudo iniciar GlupyPS.Server: {}", e))?;

    server.push_log(format!("[GlupyPS] Iniciando servidor desde {} (PID {})...", server_dir.display(), child.id()));

    let log_dir = server_dir.join("logs");
    let _ = fs::create_dir_all(&log_dir);
    let log_file_path = log_dir.join("server.log");
    let log_file = Arc::new(Mutex::new(
        fs::OpenOptions::new()
            .create(true)
            .append(true)
            .open(&log_file_path)
            .ok(),
    ));
    if let Ok(mut fguard) = log_file.lock() {
        if let Some(f) = fguard.as_mut() {
            use std::io::Write;
            let _ = writeln!(f, "\n=== GlupyPS.Server iniciado (PID {}) ===", child.id());
        }
    }

    if let Some(stdout) = child.stdout.take() {
        let logs = Arc::clone(&server.logs);
        let lf = Arc::clone(&log_file);
        thread::spawn(move || {
            use std::io::Write;
            let reader = BufReader::new(stdout);
            for line in reader.lines().map_while(Result::ok) {
                if let Ok(mut fguard) = lf.lock() {
                    if let Some(f) = fguard.as_mut() {
                        let _ = writeln!(f, "{}", line);
                    }
                }
                if let Ok(mut buf) = logs.lock() {
                    if buf.len() >= MAX_LOG_LINES { buf.pop_front(); }
                    buf.push_back(line);
                }
            }
        });
    }

    if let Some(stderr) = child.stderr.take() {
        let logs = Arc::clone(&server.logs);
        let lf = Arc::clone(&log_file);
        thread::spawn(move || {
            use std::io::Write;
            let reader = BufReader::new(stderr);
            for line in reader.lines().map_while(Result::ok) {
                let formatted = format!("[ERR] {}", line);
                if let Ok(mut fguard) = lf.lock() {
                    if let Some(f) = fguard.as_mut() {
                        let _ = writeln!(f, "{}", formatted);
                    }
                }
                if let Ok(mut buf) = logs.lock() {
                    if buf.len() >= MAX_LOG_LINES { buf.pop_front(); }
                    buf.push_back(formatted);
                }
            }
        });
    }

    if let Ok(mut guard) = server.child.lock() {
        *guard = Some(child);
    }

    Ok("GlupyPS.Server iniciado en segundo plano.".to_string())
}

fn stop_server_process(server: &ServerState) -> Result<bool, String> {
    let stopped_managed = server.stop_managed()?;
    let mut stopped_any = stopped_managed;

    if is_port_open(5000) {
        #[cfg(windows)]
        {
            let _ = hidden_cmd("powershell")
                .args([
                    "-NoProfile",
                    "-Command",
                    "Get-NetTCPConnection -LocalPort 5000 -State Listen -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue }",
                ])
                .output();
            stopped_any = true;
        }
    }

    for _ in 0..20 {
        if !is_port_open(5000) {
            break;
        }
        thread::sleep(Duration::from_millis(200));
    }
    Ok(stopped_any)
}

/// Garantiza que el puerto 5000 quede libre para GlupyPS y arranca el servidor.
/// Si otro servidor (por ejemplo SchaleServer) ocupa el puerto, lo detiene primero.
fn start_server_force(server: &ServerState) -> Result<String, String> {
    if server.is_managed_running() {
        return Ok("GlupyPS.Server ya está en ejecución.".to_string());
    }
    if is_port_open(5000) {
        server.push_log(
            "[GlupyPS] Puerto 5000 ocupado; deteniendo el servidor anterior para arrancar GlupyPS..."
                .to_string(),
        );
        let _ = stop_server_process(server);
        if is_port_open(5000) {
            return Err(
                "No se pudo liberar el puerto 5000; hay otro proceso usándolo.".to_string(),
            );
        }
    }
    start_server_process(server)
}

#[tauri::command]
fn get_local_status(server: State<'_, ServerState>) -> Value {
    let server_dir = resolve_server_dir();
    let dir_str = server_dir
        .as_ref()
        .map(|p| p.display().to_string())
        .unwrap_or_else(|| server_update::managed_server_dir().display().to_string());
    let has_binary = server_dir.as_ref().and_then(|p| resolve_server_binary(p)).is_some();
    let port443 = is_port_open(443);
    let port5000 = is_port_open(5000);
    let managed_running = server.is_managed_running();
    let source_dir = server_update::effective_source_root(&load_settings())
        .map(|p| p.display().to_string())
        .unwrap_or_default();
    let local_commit = server_dir
        .as_ref()
        .map(|p| server_update::read_commit_marker(p))
        .unwrap_or_default();
    let busy = server.busy.load(Ordering::SeqCst);
    let build_status = server.current_build_status();
    let update = server_update::last_update(&server);
    // GlupyPS.Server escucha en 443 y 5000. Si solo hay algo en 5000 (por ejemplo
    // SchaleServer), no debemos hacer creer al usuario que GlupyPS ya está en marcha.
    let glupy_running = managed_running || (port443 && port5000);

    json!({
        "serverDir": dir_str,
        "sourceDir": source_dir,
        "localCommit": local_commit,
        "busy": busy,
        "buildStatus": build_status,
        "port443": port443,
        "port5000": port5000,
        "serverRunning": glupy_running,
        "managedRunning": managed_running,
        "hostsActive": is_hosts_active(),
        "hasCustomBuild": has_binary,
        "update": update
    })
}

#[tauri::command]
async fn start_custom_server(app: tauri::AppHandle) -> Result<String, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let server = app.state::<ServerState>();
        if server.busy.load(Ordering::SeqCst) {
            return Err("Hay una compilación en curso. Espera a que termine.".to_string());
        }
        start_server_force(server.inner())
    })
    .await
    .map_err(|e| format!("Error iniciando el servidor: {e}"))?
}

#[tauri::command]
fn stop_custom_server(server: State<'_, ServerState>) -> Result<String, String> {
    let stopped = stop_server_process(server.inner())?;
    if stopped {
        server.push_log("[GlupyPS] Servidor detenido por el usuario.".to_string());
        Ok("GlupyPS.Server detenido correctamente.".to_string())
    } else {
        server.push_log("[GlupyPS] No había servidor en ejecución.".to_string());
        Ok("GlupyPS.Server no estaba en ejecución.".to_string())
    }
}

#[tauri::command]
fn get_server_logs(server: State<'_, ServerState>) -> Vec<String> {
    server.logs.lock().map(|buf| buf.iter().cloned().collect()).unwrap_or_default()
}

#[tauri::command]
fn clear_server_logs(server: State<'_, ServerState>) {
    if let Ok(mut buf) = server.logs.lock() {
        buf.clear();
    }
}

#[tauri::command]
fn open_logs_dir() -> Result<String, String> {
    let srv_dir = resolve_server_dir()
        .unwrap_or_else(server_update::managed_server_dir);
    let log_dir = srv_dir.join("logs");
    fs::create_dir_all(&log_dir)
        .map_err(|e| format!("No se pudo crear la carpeta de logs: {}", e))?;
    #[cfg(windows)]
    {
        Command::new("explorer")
            .arg(&log_dir)
            .spawn()
            .map_err(|e| format!("No se pudo abrir la carpeta de logs: {}", e))?;
    }
    Ok(log_dir.display().to_string())
}

fn write_hosts_file(hpath: &Path, content: &str) -> Result<(), String> {
    if let Ok(meta) = fs::metadata(hpath) {
        let mut perms = meta.permissions();
        if perms.readonly() {
            perms.set_readonly(false);
            let _ = fs::set_permissions(hpath, perms);
        }
    }
    #[cfg(windows)]
    {
        let _ = hidden_cmd("attrib")
            .args(["-r", "-s", "-h", &hpath.display().to_string()])
            .output();
    }

    if fs::write(hpath, content).is_ok() {
        return Ok(());
    }

    // Fallback: open in-place without recreating the file (some AVs allow in-place write)
    {
        use std::io::Write;
        if let Ok(mut f) = fs::OpenOptions::new().write(true).truncate(true).open(hpath) {
            if f.write_all(content.as_bytes()).is_ok() && f.flush().is_ok() {
                return Ok(());
            }
        }
    }

    Err(format!(
        "No se pudo escribir en {}. Ejecuta GlupyPS GM Tools como Administrador y revisa si tu antivirus o Windows Defender bloquea el archivo hosts.",
        hpath.display()
    ))
}

#[tauri::command]
fn activate_glupyps(server_ip: Option<String>, server: State<'_, ServerState>) -> Result<String, String> {
    let ip = server_ip.unwrap_or_else(|| "127.0.0.1".to_string()).trim().to_string();
    let target_ip = if ip.is_empty() { "127.0.0.1".to_string() } else { ip };

    let hpath = hosts_path();
    let existing = fs::read_to_string(&hpath).unwrap_or_default();
    let mut cleaned = strip_glupy_hosts(&existing);
    cleaned.push_str("\r\n");
    cleaned.push_str(HOSTS_MARKER_START);
    cleaned.push_str("\r\n");
    for domain in BD2_DOMAINS {
        cleaned.push_str(&format!("{} {}\r\n", target_ip, domain));
    }
    cleaned.push_str(HOSTS_MARKER_END);
    cleaned.push_str("\r\n");

    write_hosts_file(&hpath, &cleaned)?;
    server.push_log(format!("[Activador] hosts actualizado -> {} ({} dominios)", target_ip, BD2_DOMAINS.len()));

    #[cfg(windows)]
    {
        let srv_dir = resolve_server_dir()
            .unwrap_or_else(server_update::managed_server_dir);
        let pfx = ensure_site_pfx(&srv_dir);
        if pfx.exists() {
            let out = hidden_cmd("certutil")
                .args(["-f", "-p", "bd2", "-importpfx", "Root", &pfx.display().to_string()])
                .output()
                .map_err(|e| format!("Error ejecutando certutil: {}", e))?;
            if !out.status.success() {
                let stderr = String::from_utf8_lossy(&out.stderr);
                let stdout = String::from_utf8_lossy(&out.stdout);
                return Err(format!("No se pudo instalar site.pfx: {} {}", stdout.trim(), stderr.trim()));
            }
            server.push_log("[Activador] Certificado site.pfx instalado en Entidades de certificación raíz.".to_string());
        }
        let _ = hidden_cmd("ipconfig").arg("/flushdns").output();
    }

    Ok(format!("GlupyPS activado hacia {} (hosts + certificado instalados).", target_ip))
}

#[tauri::command]
fn deactivate_glupyps(server: State<'_, ServerState>) -> Result<String, String> {
    let hpath = hosts_path();
    let existing = fs::read_to_string(&hpath).unwrap_or_default();
    let cleaned = strip_glupy_hosts(&existing);
    write_hosts_file(&hpath, &cleaned)?;
    #[cfg(windows)]
    {
        let _ = hidden_cmd("ipconfig").arg("/flushdns").output();
    }
    server.push_log("[Activador] Entradas GlupyPS eliminadas de hosts.".to_string());
    Ok("Archivo hosts restaurado (GlupyPS desactivado).".to_string())
}

fn main() {
    let client = Client::builder()
        .danger_accept_invalid_certs(true)
        .timeout(Duration::from_secs(20))
        .build()
        .expect("No se pudo crear el cliente HTTP");

    let app = tauri::Builder::default()
        .manage(HttpState { client })
        .manage(ServerState::new())
        .invoke_handler(tauri::generate_handler![
            save_admin_token,
            load_admin_token,
            clear_admin_token,
            set_server_dir,
            pick_server_dir,
            get_game_settings,
            pick_game_exe,
            launch_game,
            gm_request,
            get_local_status,
            start_custom_server,
            stop_custom_server,
            get_server_logs,
            clear_server_logs,
            open_logs_dir,
            activate_glupyps,
            deactivate_glupyps,
            server_update::check_server_update,
            server_update::build_server,
        ])
        .build(tauri::generate_context!())
        .expect("error al construir GlupyPS GM Tools");

    app.run(|app_handle, event| {
        if let RunEvent::Exit = event {
            let state = app_handle.state::<ServerState>();
            let _ = state.stop_managed();
        }
    });
}
