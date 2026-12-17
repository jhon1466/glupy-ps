import { createSignal } from 'solid-js';

export type Language = 'es' | 'en' | 'ja' | 'zh';

export const languages: { value: Language; label: string }[] = [
  { value: 'es', label: 'ES' },
  { value: 'en', label: 'EN' },
  { value: 'ja', label: '日本語' },
  { value: 'zh', label: '中文' },
];

const STORAGE_KEY = 'glupy-gm.lang';

function initialLang(): Language {
  try {
    const saved = localStorage.getItem(STORAGE_KEY) as Language | null;
    if (saved && languages.some((l) => l.value === saved)) return saved;
  } catch {}
  return 'es';
}

const [lang, setLangSignal] = createSignal<Language>(initialLang());
export { lang };

export function setLang(value: Language) {
  setLangSignal(value);
  try {
    localStorage.setItem(STORAGE_KEY, value);
  } catch {}
  if (typeof document !== 'undefined') document.documentElement.lang = value;
}

const T: Record<string, [string, string, string]> = {
  // Navigation & Shell
  'Servidor y Control': ['Server & Control', 'サーバー管理', '服务器与控制'],
  'Resumen': ['Overview', '概要', '总览'],
  'Cuentas y Monedas': ['Accounts & Currency', 'アカウントと通貨', '账号与货币'],
  'Personajes': ['Characters', 'キャラクター', '角色管理'],
  'Correo y Regalos': ['Mail & Rewards', 'メールと報酬', '邮件与发放'],
  'Trucos y Misiones': ['Cheats & Quests', 'チートとクエスト', '作弊与任务'],
  'Conectado': ['Connected', '接続済み', '已连接'],
  'Sin conexión': ['Disconnected', '未接続', '未连接'],
  'Actividad': ['Activity', 'アクティビティ', '动态'],
  'Esperando conexión con GlupyPS...': ['Waiting for GlupyPS...', 'GlupyPS への接続を待機中...', '正在等待连接 GlupyPS...'],
  'GM CONTROL': ['GM CONTROL', 'GM コントロール', 'GM 控制台'],
  'WORKSPACE': ['WORKSPACE', 'ワークスペース', '工作区'],

  // Login
  'ACCESO ADMIN': ['ADMIN ACCESS', '管理者アクセス', '管理员登录'],
  'Conectar a GlupyPS.Server': ['Connect to GlupyPS.Server', 'GlupyPS.Server に接続', '连接到 GlupyPS.Server'],
  'Inicia sesión con tu cuenta administradora de GlupyPS. El token se guarda de forma segura en Windows Credential Manager.': [
    'Sign in with your GlupyPS admin account. The token is stored securely in Windows Credential Manager.',
    'GlupyPS の管理者アカウントでログインしてください。トークンは Windows 資格情報マネージャーに保存されます。',
    '使用 GlupyPS 管理员账号登录。令牌会安全地保存在 Windows 凭据管理器中。',
  ],
  'URL del Servidor': ['Server URL', 'サーバー URL', '服务器地址'],
  'Usuario Admin': ['Admin User', '管理者ユーザー', '管理员账号'],
  'Contraseña': ['Password', 'パスワード', '密码'],
  'Cuenta inicial: admin / admin1234 · Luego puedes crear tus propias cuentas GM en Cuentas.': [
    'Initial account: admin / admin1234 · You can then create your own GM accounts in Accounts.',
    '初期アカウント: admin / admin1234 · その後「アカウント」から独自の GM アカウントを作成できます。',
    '初始账号：admin / admin1234 · 之后可在“账号”中创建自己的 GM 账号。',
  ],
  'Iniciar sesión': ['Sign in', 'ログイン', '登录'],
  'Cerrar sesión': ['Sign out', 'ログアウト', '退出登录'],
  'Actualizar': ['Refresh', '更新', '刷新'],
  'Guardar': ['Save', '保存', '保存'],
  'Eliminar': ['Delete', '削除', '删除'],
  'Enviar': ['Send', '送信', '发送'],
  'Buscar': ['Search', '検索', '搜索'],

  // Server Control
  'Activador y Servidor': ['Activator & Server', 'アクティベーターとサーバー', '激活器与服务器'],
  'Control Local de GlupyPS': ['Local GlupyPS Control', 'ローカル GlupyPS 管理', '本地 GlupyPS 控制'],
  'Activador de hosts/certificado, control del servidor y consola en vivo (cliente 2.34.13)': [
    'Hosts/certificate activator, server control, and live console (client 2.34.13)',
    'hosts/証明書アクティベーター・サーバー管理・リアルタイムログ (2.34.13)',
    'hosts/证书激活器、服务端控制与实时日志（客户端 2.34.13）',
  ],
  'Activar GlupyPS (hosts + cert)': ['Activate GlupyPS (hosts + cert)', 'GlupyPS を有効化 (hosts + 証明書)', '激活 GlupyPS（hosts + 证书）'],
  'Restaurar hosts': ['Restore hosts', 'hosts を復元', '还原 hosts'],
  'Iniciar GlupyPS.Server': ['Start GlupyPS.Server', 'GlupyPS.Server を起動', '启动 GlupyPS.Server'],
  'Detener Servidor': ['Stop Server', 'サーバー停止', '停止服务端'],
  'Respaldar game.db': ['Backup game.db', 'game.db をバックアップ', '备份 game.db'],
  'Logs del Servidor': ['Server Logs', 'サーバーログ', '服务端日志'],
  'Limpiar': ['Clear', 'クリア', '清空'],
  'ACTIVO': ['ACTIVE', '稼働中', '运行中'],
  'DETENIDO': ['STOPPED', '停止中', '已停止'],
  'INACTIVO': ['INACTIVE', '無効', '未激活'],
  'Actualizaciones y compilación': ['Updates & build', '更新とビルド', '更新与构建'],
  'El servidor se compila e instala en AppData; no hace falta .NET instalado en el equipo.': [
    'The server is built and installed in AppData; no .NET installation is required.',
    'サーバーは AppData にビルド・インストールされます。.NET のインストールは不要です。',
    '服务端会编译并安装到 AppData；无需在电脑上安装 .NET。',
  ],
  'Buscar actualizaciones': ['Check for updates', '更新を確認', '检查更新'],
  'Compilar servidor': ['Build server', 'サーバーをビルド', '编译服务端'],
  'Compilando...': ['Building...', 'ビルド中...', '编译中...'],
  'Actualizar y compilar': ['Update & build', '更新してビルド', '更新并编译'],
  'Repositorio': ['Repository', 'リポジトリ', '仓库'],
  'Rama': ['Branch', 'ブランチ', '分支'],
  'Código fuente': ['Source code', 'ソースコード', '源代码'],
  'Compilación local': ['Local build', 'ローカルビルド', '本地编译'],
  'Sin commits': ['No commits', 'コミットなし', '暂无提交'],
  'Repositorio aún vacío': ['Repository still empty', 'リポジトリはまだ空です', '仓库仍为空'],
  'Aún no hay commits en el repositorio. Se detectará el primero automáticamente.': [
    'There are no commits in the repository yet. The first one will be detected automatically.',
    'リポジトリにはまだコミットがありません。最初のコミットは自動的に検出されます。',
    '仓库中还没有提交。第一个提交会自动检测到。',
  ],
  'Comprobando...': ['Checking...', '確認中...', '检查中...'],
  'Actualización disponible': ['Update available', '更新があります', '有可用更新'],
  'Al día': ['Up to date', '最新です', '已是最新'],
  'Ya estás en la última versión.': ['You are up to date.', '最新バージョンです。', '已是最新版本。'],
  'Ya estás en la última versión ({sha}).': [
    'You are up to date ({sha}).',
    '最新バージョンです（{sha}）。',
    '已是最新版本（{sha}）。',
  ],
  'Compilando el servidor...': ['Building the server...', 'サーバーをビルド中...', '正在编译服务端...'],
  'No se pudo compilar el servidor. Revisa la consola.': [
    'The server could not be built. Check the console.',
    'サーバーをビルドできませんでした。コンソールを確認してください。',
    '无法编译服务端，请查看控制台。',
  ],
  'Fuente': ['Source', 'ソース', '源码'],
  'Compilación': ['Build', 'ビルド', '构建'],

  // Overview
  'Estado del Servidor': ['Server Status', 'サーバー状態', '服务器状态'],
  'Métricas en tiempo real de GlupyPS.Server y versión de recursos': [
    'Real-time metrics of GlupyPS.Server and asset versions',
    'GlupyPS.Server のリアルタイム統計とアセットバージョン',
    'GlupyPS.Server 实时统计与资源版本',
  ],
  'Jugadores': ['Players', 'プレイヤー', '玩家数'],
  'Personajes / Trajes': ['Chars / Costumes', 'キャラ / コスチューム', '角色 / 服装'],
  'Equipo / Ítems': ['Equip / Items', '装備 / アイテム', '装备 / 道具'],
  'Cuentas / Hoy': ['Accounts / Today', 'アカウント / 本日', '账号 / 今日活跃'],

  // Accounts
  'Jugador seleccionado': ['Selected player', '選択中のプレイヤー', '当前玩家'],
  'Selecciona un jugador en "Cuentas y Monedas"': [
    'Select a player in "Accounts & Currency"',
    '「アカウントと通貨」でプレイヤーを選択してください',
    '请在“账号与货币”中选择一个玩家',
  ],
  'Buscar por apodo, correo o UID...': ['Search by nickname, email or UID...', 'ニックネーム・メール・UIDで検索...', '按昵称、邮箱或 UID 搜索...'],
  'Guardar Cambios': ['Save Changes', '変更を保存', '保存更改'],
  'Oro (Gold)': ['Gold', 'ゴールド', '金币'],
  'Diamantes Gratis': ['Free Diamonds', '無償ダイヤ', '免费钻石'],
  'Diamantes Pagos': ['Paid Diamonds', '有償ダイヤ', '付费钻石'],
  'Catalizador': ['Catalyst', '触媒', '催化剂'],
  'Medallas': ['Medals', 'メダル', '勋章'],
  'Monedas Castillo': ['Evil Castle Coins', '悪魔城コイン', '恶魔城币'],
  'Millas (Mileage)': ['Mileage', 'マイレージ', '抽卡点数'],
  'Polvo de Esperanza': ['Hope Powder', '希望の粉', '希望粉末'],
  'AP Caza (Gratis)': ['Free Hunting AP', '狩猟AP(無償)', '免费狩猎体力'],
  'Tickets PvP': ['PvP Tickets', 'PvPチケット', '竞技场门票'],

  // Characters
  'Editar Personaje': ['Edit Character', 'キャラ編集', '编辑角色'],
  'Catálogo de Personajes': ['Character Catalog', 'キャラ図鑑検索', '角色图鉴搜索'],
  'Nivel': ['Level', 'レベル', '等级'],
  'Talento': ['Talent', '才能', '天赋等级'],
  'Guardar Personaje': ['Save Character', 'キャラを保存', '保存角色'],

  // Mail
  'Enviar Correo con Recompensa': ['Send Reward Mail', '報酬メール送信', '发送奖励邮件'],
  'Buscador de Ítems / Trajes': ['Item / Costume Search', 'アイテム / 衣装検索', '道具 / 服装搜索'],
  'Título del correo': ['Mail title', 'メール件名', '邮件标题'],
  'Mensaje': ['Message', '本文', '邮件内容'],
  'Tipo de Ítem': ['Item Type', 'アイテム種別', '道具类型'],
  'ID de Ítem': ['Item ID', 'アイテムID', '道具 ID'],
  'Cantidad': ['Amount', '数量', '数量'],
  'Enviar Correo': ['Send Mail', 'メール送信', '发送邮件'],

  // Cheats & Quests
  'Acciones Rápidas GM': ['Quick GM Actions', 'クイック GM 操作', '快捷 GM 操作'],
  'Maxear Amistad (Nv. 10)': ['Max Friendship (Lv. 10)', '親密度 MAX (Lv.10)', '亲密度拉满 (10级)'],
  'Desbloquear Contenido': ['Unlock Content', 'コンテンツ解放', '解锁独立玩法'],
  'Progreso de Packs / Misiones': ['Pack / Quest Progress', 'カセット / クエスト進行', '卡带 / 任务进度'],
};

export function tr(key: string, params?: Record<string, string | number>): string {
  const l = lang();
  let text = key;
  if (l !== 'es' && T[key]) {
    const idx = l === 'en' ? 0 : l === 'ja' ? 1 : 2;
    text = T[key][idx] || key;
  }
  if (params) {
    for (const [k, v] of Object.entries(params)) {
      text = text.replace(`{${k}}`, String(v));
    }
  }
  return text;
}
