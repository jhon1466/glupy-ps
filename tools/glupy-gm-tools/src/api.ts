import { invoke } from '@tauri-apps/api/core';

export function isTauriEnv(): boolean {
  return typeof window !== 'undefined' && '__TAURI_INTERNALS__' in window;
}

const LOCAL_TOKEN_KEY = 'glupy-gm.token';

export async function saveToken(token: string): Promise<void> {
  if (isTauriEnv()) {
    await invoke('save_admin_token', { token });
  } else {
    localStorage.setItem(LOCAL_TOKEN_KEY, token);
  }
}

export async function loadToken(): Promise<string | null> {
  if (isTauriEnv()) {
    return await invoke<string | null>('load_admin_token');
  }
  return localStorage.getItem(LOCAL_TOKEN_KEY);
}

export async function clearToken(): Promise<void> {
  if (isTauriEnv()) {
    await invoke('clear_admin_token');
  } else {
    localStorage.removeItem(LOCAL_TOKEN_KEY);
  }
}

export async function gmRequest<T = any>(
  baseUrl: string,
  path: string,
  method: 'GET' | 'POST' = 'GET',
  token?: string,
  body?: unknown,
): Promise<T> {
  if (isTauriEnv()) {
    return await invoke<T>('gm_request', {
      baseUrl,
      path,
      method,
      token: token ?? null,
      body: body ?? null,
    });
  }

  const url = `${baseUrl.replace(/\/+$/, '')}${path.startsWith('/') ? path : `/${path}`}`;
  const headers: Record<string, string> = {};
  if (token) headers['Authorization'] = `Bearer ${token}`;
  if (body !== undefined) headers['Content-Type'] = 'application/json';

  const res = await fetch(url, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  const text = await res.text();
  const data = text ? JSON.parse(text) : {};
  if (!res.ok) {
    throw new Error(data?.msg || data?.message || `HTTP ${res.status}`);
  }
  return data as T;
}

export type LocalStatus = {
  serverDir: string;
  sourceDir: string;
  localCommit: string;
  busy: boolean;
  buildStatus: string;
  port443: boolean;
  port5000: boolean;
  serverRunning: boolean;
  managedRunning: boolean;
  hostsActive: boolean;
  hasCustomBuild: boolean;
  update: UpdateInfo;
};

export type CommitInfo = {
  sha: string;
  message: string;
  author: string;
  date: string;
};

export type UpdateInfo = {
  checkedAt: number;
  remoteSha: string | null;
  updateAvailable: boolean;
  commits: CommitInfo[];
  error: string | null;
  emptyRepo: boolean;
  repoUrl: string;
  branch: string;
  defaultBranch: string | null;
};

export async function setServerDir(path: string): Promise<string> {
  return await invoke<string>('set_server_dir', { path });
}

export async function pickServerDir(): Promise<string | null> {
  return await invoke<string | null>('pick_server_dir');
}

export async function getLocalStatus(): Promise<LocalStatus | null> {
  if (!isTauriEnv()) return null;
  return await invoke<LocalStatus>('get_local_status');
}

export async function startCustomServer(): Promise<string> {
  return await invoke<string>('start_custom_server');
}

export async function stopCustomServer(): Promise<string> {
  return await invoke<string>('stop_custom_server');
}

export async function getServerLogs(): Promise<string[]> {
  if (!isTauriEnv()) return [];
  return await invoke<string[]>('get_server_logs');
}

export async function clearServerLogs(): Promise<void> {
  if (!isTauriEnv()) return;
  await invoke('clear_server_logs');
}

export async function openLogsDir(): Promise<string> {
  return await invoke<string>('open_logs_dir');
}

export async function checkServerUpdate(): Promise<UpdateInfo> {
  return await invoke<UpdateInfo>('check_server_update');
}

export async function buildServer(fromRemote = false): Promise<string> {
  return await invoke<string>('build_server', { fromRemote });
}

export async function activateGlupyps(serverIp = '127.0.0.1'): Promise<string> {
  return await invoke<string>('activate_glupyps', { serverIp });
}

export async function deactivateGlupyps(): Promise<string> {
  return await invoke<string>('deactivate_glupyps');
}

export type GameSettings = { gamePath: string; exists: boolean };

export async function getGameSettings(): Promise<GameSettings | null> {
  if (!isTauriEnv()) return null;
  return await invoke<GameSettings>('get_game_settings');
}

export async function pickGameExe(): Promise<string | null> {
  return await invoke<string | null>('pick_game_exe');
}

export async function launchGame(): Promise<string> {
  return await invoke<string>('launch_game');
}
