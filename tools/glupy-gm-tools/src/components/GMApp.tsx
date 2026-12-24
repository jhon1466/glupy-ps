import { createMemo, createSignal, For, onCleanup, onMount, Show, type JSX } from 'solid-js';
import {
  Activity, ArrowRight, BookOpen, CalendarDays, Check, Crown, Database, Dices, Gem, HardDrive, Heart,
  KeyRound, LayoutDashboard, LogOut, Mail, Package, Play, RefreshCw, RotateCcw, Search, Server, Shield,
  ShieldCheck, Shirt, Skull, Sparkles, Square, Swords, Terminal, Ticket, Trash2, UserPlus, Users, Wand2,
  Wifi, X, Zap, Gamepad2, FolderOpen, Download, GitBranch, Hammer,
} from 'lucide-solid';
import { lang, languages, setLang, tr, type Language } from '../i18n';
import { resolveIconUrl } from '../icons';
import {
  activateGlupyps, clearServerLogs, clearToken, deactivateGlupyps, getLocalStatus,
  getServerLogs, gmRequest, isTauriEnv, loadToken, openLogsDir, saveToken,
  startCustomServer, stopCustomServer, type LocalStatus,
  getGameSettings, pickGameExe, launchGame, type GameSettings,
  checkServerUpdate, buildServer, type UpdateInfo,
} from '../api';

type Tab = 'server' | 'overview' | 'accounts' | 'characters' | 'costumes' | 'operations' | 'events' | 'quests';

type ServerStats = {
  playerCount: number; charCount: number; costumeCount: number; equipCount: number; itemCount: number;
  mailCount: number; todayPlayers: number; clientVersion: string; assetVersion: string;
  gameDataVersion: string; uptimeSeconds: number;
};
type PlayerRow = { ownerIndex: number; userId: string; email?: string; loginDate?: number };
type AdminRow = { uid: number; userName: string; role: number };
type CharRow = { invenIndex: number; id: number; name: string; icon?: string; face?: string; level: number; hp: number; talentLevel: number; useCostume: number };
type SearchResult = { id: number; type?: number; name: string; icon?: string; face?: string };
type Equip = { invenIndex: number; id: number; name: string; icon?: string; level: number; slotType: number; useChar: number; rank?: string };
type Item = { invenIndex: number; type: number; id: number; name: string; icon?: string; count: number };
type Costume = { invenIndex: number; id: number; name: string; icon?: string; level: number; useChar?: number | null };
type Prestige = { index: number; costumeId: number; designId: number; name: string; icon?: string; isSet: boolean };
type PrestigeOption = { costumeId: number; designId: number; name: string };
type EventOption = { eventType: number; eventId: number; eventSubId: number; name: string; configured: boolean };
type GachaOption = { rowId: number; type: number; sortId: number; enabled: boolean; permanent: boolean; name: string; endTime: number };
type HuntOption = { id: number; monsterId: number; packId: number; name: string };
type QuestDef = { id: number; name: string; conditionType: number; conditionCount: number; cleared: boolean; current: boolean };
type Pack = { packId: number; name: string; started: boolean; currentQuestId: number; isComplete: boolean; clearedCount: number; totalQuests: number; quests: QuestDef[] };

const gameLang = () => ({ es: 'en', en: 'en', ja: 'ja', zh: 'zh-CN' } as const)[lang()];
const fmt = (n: number | undefined) => (n ?? 0).toLocaleString();
const shortSha = (sha?: string | null) => (sha ? sha.slice(0, 7) : '—');

function formatUptime(sec: number) {
  const h = Math.floor(sec / 3600);
  const m = Math.floor((sec % 3600) / 60);
  return h > 0 ? `${h}h ${m}m` : `${m}m ${sec % 60}s`;
}

function GameIcon(props: { sprite?: string; face?: string; fallback: string; size?: number; class?: string }) {
  const [broken, setBroken] = createSignal(false);
  const url = createMemo(() => (broken() ? null : resolveIconUrl(props.sprite, props.face)));
  const px = () => props.size ?? 34;
  return (
    <Show
      when={url()}
      fallback={
        <span
          class={`avatar shrink-0 ${props.class ?? ''}`}
          style={{ width: `${px()}px`, height: `${px()}px`, flex: `0 0 ${px()}px` }}
        >
          {props.fallback}
        </span>
      }
    >
      {(src) => (
        <img
          src={src()}
          alt=""
          loading="lazy"
          onError={() => setBroken(true)}
          class={`shrink-0 rounded-xl border border-white/15 bg-[#14111c] object-cover object-top shadow-sm ${props.class ?? ''}`}
          style={{ width: `${px()}px`, height: `${px()}px`, flex: `0 0 ${px()}px` }}
        />
      )}
    </Show>
  );
}

// Currency fields of UserInfo, in the order the game shows them.
const CURRENCIES = [
  { key: 'gold', label: 'Oro', step: 1_000_000 },
  { key: 'freeJewelry', label: 'Diamantes gratis', step: 100_000 },
  { key: 'jewelry', label: 'Diamantes pagados', step: 100_000 },
  { key: 'catalyst', label: 'Catalizador', step: 10_000 },
  { key: 'medal', label: 'Medallas PvP', step: 10_000 },
  { key: 'evilCastleCoin', label: 'Monedas del Castillo', step: 10_000 },
  { key: 'mileage', label: 'Millas', step: 10_000 },
  { key: 'hopePowder', label: 'Polvo de Esperanza', step: 10_000 },
  { key: 'freeHuntingAp', label: 'AP de caza (gratis)', step: 5_000 },
  { key: 'bonusHuntingAp', label: 'AP de caza (bonus)', step: 5_000 },
  { key: 'pvpTicket', label: 'Tickets PvP', step: 100 },
] as const;
type CurrencyKey = (typeof CURRENCIES)[number]['key'];

const MAIL_TYPES = [
  { value: 4, label: 'Oro (4)' },
  { value: 3, label: 'Diamantes gratis (3)' },
  { value: 2, label: 'Diamantes pagados (2)' },
  { value: 8, label: 'Recurso / material (8)' },
  { value: 6, label: 'Personaje (6)' },
  { value: 10, label: 'Equipo (10)' },
  { value: 11, label: 'Traje (11)' },
  { value: 14, label: 'Objeto usable (14)' },
];

const MAX_SCOPES = [
  { scope: 'chars', label: 'Personajes', desc: 'Estrellas, nivel máximo, despertar, grabado y talento.' },
  { scope: 'costumes', label: 'Trajes', desc: 'Todos los trajes, nivel máximo y potencial.' },
  { scope: 'equips', label: 'Equipo', desc: 'Completa, mejora y equipa el equipo.' },
  { scope: 'items', label: 'Materiales', desc: 'Todos los materiales y objetos.' },
  { scope: 'resources', label: 'Recursos', desc: 'Monedas y capacidad de inventario.' },
  { scope: 'all', label: 'Cuenta completa', desc: 'Todo lo anterior. Reconstruye personajes, trajes y equipo.' },
];

function StatCard(props: { icon: any; label: string; value: string; hint: string; tone: 'gold' | 'steel' | 'mint' | 'rust' }) {
  const Icon = props.icon;
  return (
    <div class="stat-card flex flex-col justify-between">
      <div class="flex items-start justify-between">
        <div class={`stat-icon ${props.tone}`}><Icon size={17} /></div>
        <div class="stat-signal"><i /><i /><i /><i /></div>
      </div>
      <div class="mt-4">
        <div class="text-[10px] font-bold uppercase tracking-[.14em] text-ice-500">{props.label}</div>
        <div class="mt-1 truncate text-[22px] font-extrabold tracking-tight text-ice-100">{props.value}</div>
        <div class="mt-1 truncate text-[11px] text-ice-500">{props.hint}</div>
      </div>
    </div>
  );
}

function CardHead(props: { icon: any; tone: 'gold' | 'steel' | 'mint' | 'rust'; title: string; caption?: string; children?: JSX.Element }) {
  const Icon = props.icon;
  return (
    <div class="card-head">
      <div class={`stat-icon ${props.tone}`}><Icon size={16} /></div>
      <div class="min-w-0 flex-1">
        <h3 class="card-title">{props.title}</h3>
        <Show when={props.caption}><p class="card-caption">{props.caption}</p></Show>
      </div>
      {props.children}
    </div>
  );
}

function PageHead(props: { title: string; subtitle: string; children?: JSX.Element }) {
  return (
    <div class="page-head">
      <div>
        <h2 class="section-title">{props.title}</h2>
        <p class="section-subtitle">{props.subtitle}</p>
      </div>
      <div class="flex items-center gap-2">{props.children}</div>
    </div>
  );
}

export default function GMApp() {
  const [tab, setTab] = createSignal<Tab>('server');
  const [baseUrl, setBaseUrl] = createSignal('http://127.0.0.1:5000');
  const [token, setToken] = createSignal('');
  const [connected, setConnected] = createSignal(false);
  const [lastAction, setLastAction] = createSignal('');
  const [toast, setToast] = createSignal<{ msg: string; error: boolean } | null>(null);
  const [busy, setBusy] = createSignal(false);

  // Local (Tauri) server control
  const [localStatus, setLocalStatus] = createSignal<LocalStatus | null>(null);
  const [serverLogs, setServerLogs] = createSignal<string[]>([]);
  const [updateInfo, setUpdateInfo] = createSignal<UpdateInfo | null>(null);
  const [checkingUpdate, setCheckingUpdate] = createSignal(false);
  const [buildingServer, setBuildingServer] = createSignal(false);
  let lastNotifiedUpdateSha: string | null = null;
  const [activatorIp, setActivatorIp] = createSignal('127.0.0.1');
  let logBoxRef: HTMLPreElement | undefined;
  const [game, setGame] = createSignal<GameSettings | null>(null);
  const [playStep, setPlayStep] = createSignal('');

  // Login
  const [loginUser, setLoginUser] = createSignal('admin');
  const [loginPass, setLoginPass] = createSignal('admin1234');

  // Overview
  const [stats, setStats] = createSignal<ServerStats | null>(null);

  // Accounts
  const [players, setPlayers] = createSignal<PlayerRow[]>([]);
  const [playerSearch, setPlayerSearch] = createSignal('');
  const [selectedUid, setSelectedUid] = createSignal<number | null>(null);
  const [accountPane, setAccountPane] = createSignal<'profile' | 'inventory'>('profile');
  const [detailEmail, setDetailEmail] = createSignal('');
  const [detailCounts, setDetailCounts] = createSignal({ costumes: 0, equips: 0, items: 0 });
  const [editUserId, setEditUserId] = createSignal('');
  const [editExp, setEditExp] = createSignal(0);
  const [wallet, setWallet] = createSignal<Record<CurrencyKey, number>>({} as Record<CurrencyKey, number>);
  const [equips, setEquips] = createSignal<Equip[]>([]);
  const [items, setItems] = createSignal<Item[]>([]);
  const [invFilter, setInvFilter] = createSignal('');
  const [directType, setDirectType] = createSignal(8);
  const [directId, setDirectId] = createSignal(1);
  const [directCount, setDirectCount] = createSignal(999);
  const [refreshing, setRefreshing] = createSignal(false);
  const [accountsView, setAccountsView] = createSignal<'players' | 'admins'>('players');
  const [admins, setAdmins] = createSignal<AdminRow[]>([]);
  const [newAdminUser, setNewAdminUser] = createSignal('');
  const [newAdminPass, setNewAdminPass] = createSignal('');

  // Characters
  const [playerChars, setPlayerChars] = createSignal<CharRow[]>([]);
  const [charFilter, setCharFilter] = createSignal('');
  const [selectedChar, setSelectedChar] = createSignal<CharRow | null>(null);
  const [charLevel, setCharLevel] = createSignal(1);
  const [charHp, setCharHp] = createSignal(0);
  const [charTalent, setCharTalent] = createSignal(1);
  const [catalogQuery, setCatalogQuery] = createSignal('');
  const [catalog, setCatalog] = createSignal<SearchResult[]>([]);
  const [newCharLevel, setNewCharLevel] = createSignal(1);
  const [newCharTalent, setNewCharTalent] = createSignal(1);

  // Costumes & prestige skins
  const [costumes, setCostumes] = createSignal<Costume[]>([]);
  const [prestigeSkins, setPrestigeSkins] = createSignal<Prestige[]>([]);
  const [costumeOptions, setCostumeOptions] = createSignal<SearchResult[]>([]);
  const [prestigeOptions, setPrestigeOptions] = createSignal<PrestigeOption[]>([]);
  const [specialOptions, setSpecialOptions] = createSignal<PrestigeOption[]>([]);
  const [costumeLevels, setCostumeLevels] = createSignal<Record<number, number>>({});
  const [costumeFilter, setCostumeFilter] = createSignal('');
  const [newCostumeId, setNewCostumeId] = createSignal(0);
  const [newCostumeLevel, setNewCostumeLevel] = createSignal(1);
  const [skinKind, setSkinKind] = createSignal<'prestige' | 'special'>('prestige');
  const [newSkinKey, setNewSkinKey] = createSignal('');
  const [newSkinEquip, setNewSkinEquip] = createSignal(true);

  // Operations / mail
  const [mailTitle, setMailTitle] = createSignal('Recompensa GlupyPS');
  const [mailMsg, setMailMsg] = createSignal('Enviado desde GlupyPS GM Tools');
  const [mailType, setMailType] = createSignal(8);
  const [mailItemId, setMailItemId] = createSignal(1);
  const [mailCount, setMailCount] = createSignal(100);
  const [itemQuery, setItemQuery] = createSignal('');
  const [itemQueryType, setItemQueryType] = createSignal('');
  const [itemResults, setItemResults] = createSignal<SearchResult[]>([]);
  const [maxOutput, setMaxOutput] = createSignal('');

  // Events / gacha / monster hunt
  const [events, setEvents] = createSignal<EventOption[]>([]);
  const [gachas, setGachas] = createSignal<GachaOption[]>([]);
  const [hunts, setHunts] = createSignal<HuntOption[]>([]);
  const [eventFilter, setEventFilter] = createSignal('');
  const [durationDays, setDurationDays] = createSignal(30);
  const [huntId, setHuntId] = createSignal(0);
  const [huntSeason, setHuntSeason] = createSignal(1);

  // Quests
  const [packs, setPacks] = createSignal<Pack[]>([]);
  const [selectedPackId, setSelectedPackId] = createSignal<number | null>(null);

  let toastTimer: number | undefined;
  function notify(msg: string, error = false) {
    setToast({ msg, error });
    if (!error) setLastAction(msg);
    clearTimeout(toastTimer);
    toastTimer = window.setTimeout(() => setToast(null), 4800);
  }

  const errText = (e: any) => (typeof e === 'string' ? e : e?.message || String(e));

  async function runRefresh(label: string, fn: () => Promise<any>) {
    if (refreshing()) return;
    setRefreshing(true);
    try {
      await fn();
      notify(tr('{label} actualizado.', { label }));
    } catch (e) {
      notify(errText(e), true);
    } finally {
      setRefreshing(false);
    }
  }

  async function addDirectItem(e: Event) {
    e.preventDefault();
    const id = requirePlayer();
    if (id === null) return;
    await act(
      '/api/glupy/cheat/add-item',
      { uid: id, type: Number(directType()), id: Number(directId()), count: Number(directCount()) },
      loadInventory,
      'Ítem añadido al inventario',
    );
  }

  async function api<T = any>(path: string, method: 'GET' | 'POST' = 'GET', body?: unknown): Promise<T> {
    return gmRequest<T>(baseUrl(), path, method, token(), body);
  }

  /** POST an action for the selected player, report it, then run `after`. */
  async function act(path: string, body: Record<string, unknown>, after?: () => Promise<void> | void, fallback = 'Hecho') {
    setBusy(true);
    try {
      const res = await api<any>(path, 'POST', body);
      notify(res?.msg || fallback);
      await after?.();
      return res;
    } catch (e) {
      notify(errText(e), true);
      return null;
    } finally {
      setBusy(false);
    }
  }

  const selectedPlayer = createMemo(() => players().find((p) => p.ownerIndex === selectedUid()) ?? null);
  const uid = () => selectedUid();

  function requirePlayer(): number | null {
    const id = uid();
    if (id === null) notify(tr('Selecciona primero un jugador en "Cuentas"'), true);
    return id;
  }

  // ───────── data loading ─────────

  async function refreshLocal() {
    try {
      const [s, logs] = await Promise.all([getLocalStatus(), getServerLogs()]);
      setLocalStatus(s);
      setServerLogs(logs);
      if (logBoxRef) logBoxRef.scrollTop = logBoxRef.scrollHeight;
    } catch {}
  }

  async function refreshAll(tok = token(), silent = false) {
    if (!tok) return;
    try {
      const [st, pl] = await Promise.all([
        gmRequest<ServerStats>(baseUrl(), '/api/glupy/stats', 'GET', tok),
        gmRequest<any>(baseUrl(), `/api/glupy/players?page=1&pageSize=200&keyword=${encodeURIComponent(playerSearch())}`, 'GET', tok),
      ]);
      setStats(st);
      const list: PlayerRow[] = (pl.list ?? pl.data ?? []).map((x: any) => ({
        ownerIndex: x.ownerIndex ?? x.OwnerIndex,
        userId: x.userId ?? x.UserId ?? `UID_${x.ownerIndex ?? x.OwnerIndex}`,
        email: x.email ?? x.Email ?? '',
        loginDate: x.loginDate ?? x.LoginDate ?? 0,
      }));
      setPlayers(list);
      setConnected(true);
      const keep = list.find((p) => p.ownerIndex === selectedUid()) ?? list[0];
      if (keep) await selectPlayer(keep.ownerIndex, tok);
    } catch (e) {
      setConnected(false);
      if (!silent) {
        notify(errText(e) || tr('No se pudo conectar con GlupyPS.Server'), true);
      }
    }
  }

  async function selectPlayer(id: number, tok = token()) {
    if (id !== selectedUid()) {
      setSelectedChar(null);
      setSelectedPackId(null);
      setEquips([]);
      setItems([]);
    }
    setSelectedUid(id);
    if (!tok) return;
    try {
      const d = await gmRequest<any>(baseUrl(), `/api/glupy/player/${id}`, 'GET', tok);
      const u = d.user ?? {};
      const pick = (k: string) => u[k] ?? u[k[0].toUpperCase() + k.slice(1)] ?? 0;
      setDetailEmail(d.email ?? '');
      setDetailCounts({ costumes: d.costumeCount ?? 0, equips: d.equipCount ?? 0, items: d.itemCount ?? 0 });
      setEditUserId(u.userId ?? u.UserId ?? '');
      setEditExp(pick('exp'));
      setWallet(Object.fromEntries(CURRENCIES.map((c) => [c.key, pick(c.key)])) as Record<CurrencyKey, number>);
      setPlayerChars(d.chars ?? []);
      const sc = selectedChar();
      if (sc) setSelectedChar((d.chars ?? []).find((c: CharRow) => c.invenIndex === sc.invenIndex) ?? null);
      await loadTabData(tab());
    } catch (e) {
      notify(errText(e), true);
    }
  }

  async function loadInventory() {
    const id = uid();
    if (id === null) return;
    try {
      const r = await api<any>(`/api/glupy/player/${id}/inventory?language=${gameLang()}`);
      setEquips(r.equips ?? []);
      setItems(r.items ?? []);
    } catch (e) { notify(errText(e), true); }
  }

  async function loadAdmins() {
    try {
      const r = await api<any>('/api/glupy/admins');
      setAdmins(r.data ?? []);
    } catch (e) { notify(errText(e), true); }
  }

  async function createAdminAccount(e: Event) {
    e.preventDefault();
    if (!newAdminUser().trim() || !newAdminPass().trim()) {
      notify(tr('Ingresa usuario y contraseña.'), true);
      return;
    }
    setBusy(true);
    try {
      const r = await api<any>('/api/glupy/admins/create', 'POST', {
        userName: newAdminUser().trim(),
        password: newAdminPass().trim(),
        role: 1,
      });
      notify(r.msg || tr('Cuenta GM creada.'));
      setNewAdminUser('');
      setNewAdminPass('');
      await loadAdmins();
    } catch (err) {
      notify(errText(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function changeAdminPass(acc: AdminRow) {
    const pwd = window.prompt(tr('Nueva contraseña para {u} (mínimo 4 caracteres):', { u: acc.userName }));
    if (!pwd) return;
    setBusy(true);
    try {
      const r = await api<any>('/api/glupy/admins/password', 'POST', { uid: acc.uid, password: pwd });
      notify(r.msg || tr('Contraseña actualizada.'));
    } catch (err) {
      notify(errText(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function deleteAdminAccount(acc: AdminRow) {
    if (!window.confirm(tr('¿Eliminar la cuenta GM "{u}"?', { u: acc.userName }))) return;
    setBusy(true);
    try {
      const r = await api<any>('/api/glupy/admins/delete', 'POST', { uid: acc.uid });
      notify(r.msg || tr('Cuenta GM eliminada.'));
      await loadAdmins();
    } catch (err) {
      notify(errText(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function loadCostumes() {
    const id = uid();
    if (id === null) return;
    try {
      const r = await api<any>(`/api/glupy/costumes/${id}?language=${gameLang()}`);
      setCostumes(r.costumes ?? []);
      setPrestigeSkins(r.prestigeSkins ?? []);
      setCostumeOptions(r.costumeOptions ?? []);
      setPrestigeOptions(r.prestigeOptions ?? []);
      setSpecialOptions(r.specialOptions ?? []);
      setCostumeLevels(Object.fromEntries((r.costumes ?? []).map((c: Costume) => [c.invenIndex, c.level])));
    } catch (e) { notify(errText(e), true); }
  }

  async function loadSchedule() {
    try {
      const r = await api<any>(`/api/glupy/schedule/options?language=${gameLang()}`);
      setEvents(r.events ?? []);
      setGachas(r.gachas ?? []);
      setHunts(r.monsterHunts ?? []);
      if (!huntId() && r.monsterHunts?.length) setHuntId(r.monsterHunts[0].id);
    } catch (e) { notify(errText(e), true); }
  }

  async function loadQuests() {
    const id = uid();
    if (id === null) return;
    try {
      const r = await api<any>(`/api/glupy/quests/${id}/packs?language=${gameLang()}`);
      const list: Pack[] = r.data ?? [];
      setPacks(list);
      if (selectedPackId() === null || !list.some((p) => p.packId === selectedPackId())) {
        const active = list.find((p) => p.started && !p.isComplete) ?? list.find((p) => p.started) ?? list[0];
        setSelectedPackId(active?.packId ?? null);
      }
    } catch (e) { notify(errText(e), true); }
  }

  async function loadTabData(next: Tab) {
    if (!connected()) return;
    if (next === 'accounts' && accountPane() === 'inventory') await loadInventory();
    if (next === 'costumes') await loadCostumes();
    if (next === 'events' && events().length === 0) await loadSchedule();
    if (next === 'quests') await loadQuests();
  }

  function switchTab(next: Tab) {
    setTab(next);
    void loadTabData(next);
  }

  // ───────── auth ─────────

  async function handleLogin(e: Event) {
    e.preventDefault();
    setBusy(true);
    try {
      const res = await gmRequest<any>(baseUrl(), '/api/glupy/login', 'POST', undefined, { userName: loginUser(), password: loginPass() });
      if (res.code !== 200 || !res.token) throw new Error(res.msg || tr('Credenciales incorrectas'));
      setToken(res.token);
      await saveToken(res.token);
      notify(tr('Conectado como {user}', { user: res.userName ?? loginUser() }));
      await refreshAll(res.token);
      if (tab() === 'server') setTab('overview');
    } catch (err) {
      notify(errText(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function handleLogout() {
    await clearToken();
    setToken('');
    setConnected(false);
    setStats(null);
    setPlayers([]);
    setSelectedUid(null);
    notify(tr('Sesión cerrada'));
  }

  // ───────── accounts ─────────

  async function savePlayer() {
    const id = requirePlayer();
    if (id === null) return;
    const w = wallet();
    await act('/api/glupy/player/update', {
      ownerIndex: id,
      userId: editUserId(),
      exp: Number(editExp()),
      ...Object.fromEntries(CURRENCIES.map((c) => [c.key, Number(w[c.key] ?? 0)])),
    }, () => refreshAll(), tr('Jugador guardado'));
  }

  async function deletePlayer() {
    const id = requirePlayer();
    if (id === null || !window.confirm(tr('¿Eliminar permanentemente al jugador #{id}? No se puede deshacer.', { id }))) return;
    await act('/api/glupy/player/delete', { ownerIndex: id }, async () => {
      setSelectedUid(null);
      await refreshAll();
    });
  }

  const filteredEquips = createMemo(() => {
    const q = invFilter().trim().toLowerCase();
    return q ? equips().filter((e) => e.name.toLowerCase().includes(q) || String(e.id).includes(q)) : equips();
  });
  const filteredItems = createMemo(() => {
    const q = invFilter().trim().toLowerCase();
    return q ? items().filter((i) => i.name.toLowerCase().includes(q) || String(i.id).includes(q)) : items();
  });

  async function removeInventory(itemRows: Item[], equipRows: Equip[]) {
    const id = requirePlayer();
    if (id === null) return;
    const total = itemRows.length + equipRows.length;
    if (!total) return;
    const question = total === 1
      ? tr('¿Eliminar {name}?', { name: (itemRows[0] ?? equipRows[0]).name })
      : tr('¿Quitar los {n} que se muestran? Se guarda un respaldo antes. Se conservan el equipo puesto o bloqueado y los objetos que el juego no deja tirar.', { n: total });
    if (!window.confirm(question)) return;
    await act('/api/glupy/inventory/remove', { uid: id, items: itemRows.map((i) => i.invenIndex), equips: equipRows.map((e) => e.invenIndex) }, loadInventory);
  }

  // ───────── characters ─────────

  const filteredChars = createMemo(() => {
    const q = charFilter().trim().toLowerCase();
    return q ? playerChars().filter((c) => c.name.toLowerCase().includes(q) || String(c.id).includes(q)) : playerChars();
  });

  function pickChar(c: CharRow) {
    setSelectedChar(c);
    setCharLevel(c.level);
    setCharHp(c.hp);
    setCharTalent(c.talentLevel);
  }

  async function saveChar() {
    const c = selectedChar();
    if (!c) return;
    await act('/api/glupy/char/update', {
      invenIndex: c.invenIndex, level: Number(charLevel()), hp: Number(charHp()), talentLevel: Number(charTalent()),
    }, () => selectPlayer(uid()!), tr('Personaje actualizado'));
  }

  async function deleteChar() {
    const c = selectedChar();
    const id = uid();
    if (!c || id === null || !window.confirm(tr('¿Quitar a {name} de la cuenta?', { name: c.name }))) return;
    await act('/api/glupy/char/delete', { uid: id, invenIndex: c.invenIndex }, async () => {
      setSelectedChar(null);
      await selectPlayer(id);
    });
  }

  async function searchCatalog() {
    try {
      const r = await api<any>(`/api/glupy/search/chars?q=${encodeURIComponent(catalogQuery())}&limit=60&language=${gameLang()}`);
      setCatalog(r.data ?? []);
    } catch (e) { notify(errText(e), true); }
  }

  async function addChar(charId: number) {
    const id = requirePlayer();
    if (id === null) return;
    await act('/api/glupy/char/add', {
      ownerIndex: id, charId, level: Number(newCharLevel()), talentLevel: Number(newCharTalent()),
    }, () => selectPlayer(id));
  }

  const ownedCharIds = createMemo(() => new Set(playerChars().map((c) => c.id)));

  // ───────── costumes ─────────

  const filteredCostumeOptions = createMemo(() => {
    const owned = new Set(costumes().map((c) => c.id));
    const q = costumeFilter().trim().toLowerCase();
    return costumeOptions()
      .filter((o) => !owned.has(o.id))
      .filter((o) => !q || o.name.toLowerCase().includes(q) || String(o.id).includes(q));
  });

  const skinChoices = createMemo(() => (skinKind() === 'prestige' ? prestigeOptions() : specialOptions()));

  async function addCostume() {
    const id = requirePlayer();
    const cid = Number(newCostumeId()) || filteredCostumeOptions()[0]?.id;
    if (id === null || !cid) return;
    await act('/api/glupy/costume/add', { uid: id, costumeId: cid, level: Number(newCostumeLevel()) }, loadCostumes);
  }

  async function addSkin() {
    const id = requirePlayer();
    const key = newSkinKey() || (skinChoices()[0] ? `${skinChoices()[0].costumeId}|${skinChoices()[0].designId}` : '');
    if (id === null || !key) return;
    const [costumeId, designId] = key.split('|').map(Number);
    await act('/api/glupy/prestige/set', { uid: id, costumeId, designId, isSet: newSkinEquip() }, loadCostumes);
  }

  // ───────── operations ─────────

  async function cheat(path: string) {
    const id = requirePlayer();
    if (id === null) return;
    await act(path, { uid: id }, () => selectPlayer(id));
  }

  async function maxAccount(scope: string, label: string) {
    const id = requirePlayer();
    if (id === null) return;
    const warn = scope === 'all'
      ? tr('Se reconstruirán personajes, trajes y equipo de #{id}. Sal del juego antes de continuar. ¿Seguir?', { id })
      : tr('¿Aplicar «{label}» a la cuenta #{id}? Se crea un respaldo automático antes.', { label, id });
    if (!window.confirm(warn)) return;
    setMaxOutput('');
    const res = await act('/api/glupy/cheat/max-account', { uid: id, scope }, () => selectPlayer(id));
    if (res?.output) setMaxOutput(res.output);
  }

  async function sendMail(e: Event) {
    e.preventDefault();
    const id = requirePlayer();
    if (id === null) return;
    await act('/api/glupy/mail/send', {
      ownerIndex: id, type: Number(mailType()), itemId: Number(mailItemId()), count: Number(mailCount()),
      title: mailTitle(), message: mailMsg(),
    }, undefined, tr('Correo enviado'));
  }

  async function searchItems() {
    if (!itemQuery().trim()) return;
    try {
      const typeParam = itemQueryType() ? `&type=${itemQueryType()}` : '';
      const r = await api<any>(`/api/glupy/search/items?q=${encodeURIComponent(itemQuery())}&limit=60&language=${gameLang()}${typeParam}`);
      setItemResults(r.data ?? []);
    } catch (e) { notify(errText(e), true); }
  }

  async function backupDb() {
    await act('/api/glupy/backup', {}, undefined, tr('Respaldo creado'));
  }

  // ───────── events ─────────

  const filteredEvents = createMemo(() => {
    const q = eventFilter().trim().toLowerCase();
    return q ? events().filter((e) => e.name.toLowerCase().includes(q) || String(e.eventId).includes(q)) : events();
  });

  // ───────── quests ─────────

  const selectedPack = createMemo(() => packs().find((p) => p.packId === selectedPackId()) ?? null);

  async function questAction(path: string, packId: number, questId = 0) {
    const id = requirePlayer();
    if (id === null) return;
    await act(path, { uid: id, packId, questId }, loadQuests);
  }

  // ───────── play ─────────

  const waitFor = async (ok: () => boolean, seconds: number) => {
    for (let i = 0; i < seconds * 2 && !ok(); i++) {
      await new Promise((r) => setTimeout(r, 500));
      await refreshLocal();
    }
    return ok();
  };

  async function checkForUpdates(silent = false) {
    if (!isTauriEnv()) return;
    setCheckingUpdate(true);
    try {
      const info = await checkServerUpdate();
      setUpdateInfo(info);
      const remoteSha = info.remoteSha;
      if (info.updateAvailable && remoteSha) {
        if (!silent || remoteSha !== lastNotifiedUpdateSha) {
          lastNotifiedUpdateSha = remoteSha;
          notify(`${tr('Actualización disponible')} · ${shortSha(remoteSha)}`);
        }
      } else if (!silent && remoteSha && !info.error && !info.emptyRepo) {
        notify(tr('Ya estás en la última versión.'));
      }
      if (!silent && info.error) notify(info.error, true);
    } catch (e) {
      if (!silent) notify(errText(e), true);
    } finally {
      setCheckingUpdate(false);
    }
  }

  async function buildServerAction(fromRemote: boolean) {
    setBuildingServer(true);
    try {
      notify(await buildServer(fromRemote));
      await refreshLocal();
      await checkForUpdates(true);
    } catch (e) {
      notify(errText(e), true);
      await refreshLocal();
    } finally {
      setBuildingServer(false);
    }
  }

  /** Activate hosts, start the server if needed, wait for 443 and open the game. */
  async function play() {
    setBusy(true);
    try {
      await refreshLocal();
      if (!localStatus()?.hasCustomBuild) {
        setPlayStep(tr('Compilando el servidor...'));
        await buildServerAction(false);
        await refreshLocal();
        if (!localStatus()?.hasCustomBuild) {
          throw new Error(tr('No se pudo compilar el servidor. Revisa la consola.'));
        }
      }
      if (!localStatus()?.hostsActive) {
        setPlayStep(tr('Activando hosts y certificado...'));
        await activateGlupyps(activatorIp());
      }
      if (!localStatus()?.serverRunning) {
        setPlayStep(tr('Iniciando GlupyPS.Server...'));
        await startCustomServer();
      }
      setPlayStep(tr('Esperando al servidor (puerto 443)...'));
      if (!(await waitFor(() => !!localStatus()?.port443, 40))) throw new Error(tr('El servidor no abrió el puerto 443. Revisa la consola.'));
      setPlayStep(tr('Abriendo BrownDust II...'));
      notify(await launchGame());
    } catch (e) {
      notify(errText(e), true);
    } finally {
      setPlayStep('');
      setBusy(false);
      await refreshLocal();
    }
  }

  // ───────── lifecycle ─────────

  onMount(async () => {
    await refreshLocal();
    setGame(await getGameSettings().catch(() => null));
    const poll = window.setInterval(() => { if (tab() === 'server') refreshLocal(); }, 1500);
    onCleanup(() => window.clearInterval(poll));
    if (isTauriEnv()) {
      void checkForUpdates(true);
      const updatePoll = window.setInterval(() => { void checkForUpdates(true); }, 10 * 60 * 1000);
      onCleanup(() => window.clearInterval(updatePoll));
    }
    const saved = await loadToken();
    if (saved) {
      setToken(saved);
      if (!isTauriEnv() || localStatus()?.port5000 || localStatus()?.serverRunning) {
        await refreshAll(saved, true);
      }
    }
  });

  const navItems: { id: Tab; label: string; icon: any; needsPlayer?: boolean }[] = [
    { id: 'server', label: 'Activador y Servidor', icon: Server },
    { id: 'overview', label: 'Resumen', icon: LayoutDashboard },
    { id: 'accounts', label: 'Cuentas y Monedas', icon: Users },
    { id: 'characters', label: 'Personajes', icon: Swords, needsPlayer: true },
    { id: 'costumes', label: 'Trajes y Skins', icon: Shirt, needsPlayer: true },
    { id: 'operations', label: 'Operaciones y Correo', icon: Wand2, needsPlayer: true },
    { id: 'events', label: 'Eventos y Gacha', icon: CalendarDays },
    { id: 'quests', label: 'Misiones', icon: BookOpen, needsPlayer: true },
  ];
  const current = createMemo(() => navItems.find((n) => n.id === tab())!);

  const NoPlayer = () => (
    <div class="surface-card empty-state">
      <Users size={22} class="text-ice-500" />
      {tr('Selecciona un jugador en "Cuentas y Monedas" para usar esta sección.')}
      <button class="secondary-button mt-1" onClick={() => switchTab('accounts')}>{tr('Ir a Cuentas')}</button>
    </div>
  );

  return (
    <div class="app-shell flex h-screen w-screen overflow-hidden text-ice-100">
      {/* ── Sidebar ── */}
      <aside class="sidebar flex w-[248px] shrink-0 flex-col border-r border-white/[0.07] px-4 py-5">
        <div class="flex items-center gap-3 px-2 pb-6">
          <div class="brand-mark size-11 overflow-hidden rounded-xl border border-gold-300/35 bg-white shadow-lg">
            <img src="/glupy-icon.png" alt="" class="size-full object-cover" />
          </div>
          <div>
            <div class="text-[15px] font-black tracking-[.2em] text-ice-100">GLUPYPS</div>
            <div class="mt-0.5 text-[10px] font-semibold tracking-[.24em] text-gold-300">{tr('GM CONTROL')}</div>
          </div>
        </div>

        <div class="mb-2 flex items-center justify-between px-3 text-[10px] font-bold uppercase tracking-[.2em] text-ice-500">
          <span>{tr('WORKSPACE')}</span>
          <select class="language-select" value={lang()} onChange={(e) => setLang(e.currentTarget.value as Language)}>
            <For each={languages}>{(l) => <option value={l.value}>{l.label}</option>}</For>
          </select>
        </div>

        <nav class="flex flex-col gap-1">
          <For each={navItems}>
            {(item) => {
              const Icon = item.icon;
              return (
                <button
                  onClick={() => switchTab(item.id)}
                  class={`nav-item flex h-10 items-center gap-3 rounded-lg px-3 text-left text-[12.5px] font-semibold transition ${
                    tab() === item.id ? 'active-nav' : 'text-ice-300 hover:bg-white/[0.045] hover:text-white'
                  }`}
                >
                  <Icon size={16} stroke-width={1.8} class={tab() === item.id ? 'text-gold-300' : 'text-ice-500'} />
                  <span class="truncate">{tr(item.label)}</span>
                  <Show when={tab() === item.id}><ArrowRight class="ml-auto text-gold-300" size={14} /></Show>
                </button>
              );
            }}
          </For>
        </nav>

        <div class="mt-6 mb-2 px-3 text-[10px] font-bold uppercase tracking-[.2em] text-ice-500">{tr('SERVIDOR')}</div>
        <div class="mx-1 rounded-xl border border-white/[0.07] bg-white/[0.025] p-3">
          <div class="flex items-center gap-2 text-xs font-semibold">
            <span class={`status-dot ${connected() ? 'online' : ''}`} />
            {connected() ? tr('GlupyPS conectado') : tr('Sin conexión')}
          </div>
          <div class="mt-1.5 truncate pl-4 font-mono text-[11px] text-ice-500">{baseUrl().replace(/^https?:\/\//, '')}</div>
          <Show when={selectedPlayer()}>
            <div class="mt-2 truncate border-t border-white/[0.06] pt-2 text-[11px] text-ice-300">
              {tr('Jugador')}: <span class="font-mono text-gold-300">#{selectedPlayer()!.ownerIndex}</span> · {selectedPlayer()!.userId}
            </div>
          </Show>
        </div>

        <div class="mt-auto rounded-xl border border-white/[0.07] bg-black/20 p-3.5">
          <div class="mb-1.5 flex items-center gap-2 text-xs font-bold text-ice-100">
            <Activity size={14} class="text-gold-300" /> {tr('Actividad')}
          </div>
          <p class="m-0 line-clamp-2 text-[11px] leading-relaxed text-ice-500">
            {lastAction() || tr('Esperando conexión con GlupyPS.Server...')}
          </p>
        </div>
        <div class="mt-3 flex items-center justify-between px-2 text-[10px] text-ice-500">
          <span>{tr('Cliente BD2')}</span>
          <span class="font-mono">{stats()?.clientVersion || '2.40.16'}</span>
        </div>
      </aside>

      {/* ── Main ── */}
      <main class="main-canvas relative flex min-w-0 flex-1 flex-col overflow-hidden">
        <header class="topbar flex h-[70px] shrink-0 items-center justify-between border-b border-white/[0.07] px-8">
          <div>
            <div class="text-[10px] font-bold uppercase tracking-[.2em] text-ice-500">
              GlupyPS / <span class="text-gold-300">{tr(current().label)}</span>
            </div>
            <h1 class="mt-1 text-[18px] font-bold tracking-wide text-ice-100">{tr(current().label)}</h1>
          </div>
          <div class="flex items-center gap-2.5">
            <Show when={selectedPlayer() && current().needsPlayer}>
              <span class="tiny-chip muted-chip">#{selectedPlayer()!.ownerIndex} · {selectedPlayer()!.userId}</span>
            </Show>
            <div class={`flex items-center gap-2 rounded-lg border px-3 py-2 text-[11px] font-bold ${
              connected() ? 'border-gold-400/25 bg-gold-400/[0.08] text-gold-300' : 'border-white/[0.08] bg-white/[0.025] text-ice-500'
            }`}>
              <Wifi size={13} /> {connected() ? 'ONLINE' : 'OFFLINE'}
            </div>
            <Show when={connected()}>
              <button class="icon-button" disabled={refreshing()} title={tr('Actualizar')} onClick={() => runRefresh(tr('Panel'), async () => { await Promise.all([refreshAll(), refreshLocal()]); })}>
                <RefreshCw size={14} class={refreshing() ? 'animate-spin' : ''} />
              </button>
              <button class="icon-button" title={tr('Cerrar sesión')} onClick={handleLogout}><LogOut size={14} /></button>
            </Show>
          </div>
        </header>

        <div class="content-scroll flex-1 overflow-y-auto px-8 py-6">
          <div class="mx-auto max-w-[1120px]">
            {/* Connect banner on every API tab while offline */}
            <Show when={!connected() && tab() !== 'server'}>
              <section class="connect-card relative mb-6 overflow-hidden rounded-2xl p-6 shadow-[0_20px_70px_#0005]">
                <div class="relative flex flex-wrap items-center justify-between gap-6">
                  <div class="max-w-sm">
                    <div class="mb-2 flex items-center gap-2 text-[10px] font-bold uppercase tracking-[.2em] text-gold-300">
                      <ShieldCheck size={14} /> {tr('ACCESO ADMIN')}
                    </div>
                    <h2 class="m-0 text-lg font-bold text-ice-100">{tr('Conectar a GlupyPS.Server')}</h2>
                    <p class="mb-0 mt-1.5 text-xs leading-relaxed text-ice-500">
                      {tr('Usa la cuenta administradora de game.db. El token se guarda en el Administrador de credenciales de Windows.')}
                    </p>
                  </div>
                  <form class="grid min-w-[460px] flex-1 grid-cols-3 items-end gap-2.5" onSubmit={handleLogin}>
                    <label class="field-label">{tr('URL del Servidor')}
                      <input class="input-field" value={baseUrl()} onInput={(e) => setBaseUrl(e.currentTarget.value)} />
                    </label>
                    <label class="field-label">{tr('Usuario Admin')}
                      <input class="input-field" value={loginUser()} onInput={(e) => setLoginUser(e.currentTarget.value)} />
                    </label>
                    <label class="field-label">{tr('Contraseña')}
                      <input class="input-field" type="password" value={loginPass()} onInput={(e) => setLoginPass(e.currentTarget.value)} />
                    </label>
                    <div class="col-span-3 pt-1">
                      <button type="submit" class="primary-button" disabled={busy()}><KeyRound size={14} /> {tr('Iniciar sesión')}</button>
                    </div>
                  </form>
                </div>
              </section>
            </Show>

            {/* ═════════ SERVER ═════════ */}
            <Show when={tab() === 'server'}>
              <PageHead title={tr('Activador y Servidor')} subtitle={tr('Hosts y certificado, arranque de GlupyPS.Server y consola en vivo')}>
                <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Estado local'), refreshLocal)}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Actualizar')}</button>
              </PageHead>

              <Show when={isTauriEnv()}>
                <section class="connect-card relative mb-5 overflow-hidden rounded-2xl p-5">
                  <div class="relative flex items-center gap-5">
                    <div class="stat-icon gold !size-12"><Gamepad2 size={22} /></div>
                    <div class="min-w-0 flex-1">
                      <h3 class="card-title !text-[15px]">BrownDust II</h3>
                      <p class={`card-caption truncate font-mono ${game()?.exists ? '' : '!text-rust-300'}`}>
                        {game()?.gamePath || tr('Juego no encontrado: pulsa Elegir y selecciona BrownDust II.exe')}
                      </p>
                      <p class="card-caption">{playStep() || tr('Jugar activa hosts y certificado, inicia el servidor si hace falta y abre el juego.')}</p>
                    </div>
                    <button class="secondary-button" disabled={busy()} onClick={async () => {
                      try { if (await pickGameExe()) setGame(await getGameSettings()); } catch (e) { notify(errText(e), true); }
                    }}><FolderOpen size={14} /> {tr('Elegir')}</button>
                    <button class="primary-button !min-h-[44px] !px-7 !text-[13px]" disabled={busy() || buildingServer() || !game()?.exists} onClick={play}>
                      <Play size={16} /> {playStep() ? tr('Preparando...') : tr('Jugar')}
                    </button>
                  </div>
                </section>
              </Show>

              <div class="mb-5 grid grid-cols-3 gap-4">
                <StatCard icon={Shield} label={tr('Activador (hosts)')} value={localStatus()?.hostsActive ? tr('ACTIVO') : tr('INACTIVO')}
                  hint={tr('8 dominios BD2 → {ip}', { ip: activatorIp() })} tone={localStatus()?.hostsActive ? 'mint' : 'steel'} />
                <StatCard icon={Server} label="GlupyPS.Server" value={localStatus()?.serverRunning ? tr('EN MARCHA') : tr('DETENIDO')}
                  hint={`443 ${localStatus()?.port443 ? '●' : '○'} · 5000 ${localStatus()?.port5000 ? '●' : '○'}`} tone={localStatus()?.serverRunning ? 'mint' : 'rust'} />
                <StatCard icon={Database} label={tr('API GM')} value={connected() ? tr('Conectada') : tr('Sin sesión')}
                  hint={baseUrl()} tone={connected() ? 'gold' : 'steel'} />
              </div>

              <div class="mb-5 grid grid-cols-2 gap-4">
                <section class="surface-card p-5">
                  <CardHead icon={Zap} tone="gold" title={tr('Control local')}
                    caption={isTauriEnv() ? (localStatus()?.serverDir || tr('Carpeta del servidor no encontrada')) : tr('Modo navegador: el control local solo funciona en la app de escritorio')} />
                  <Show when={isTauriEnv()} fallback={<div class="warn-note">{tr('Abre GlupyPS GM Tools (Tauri) como Administrador para iniciar el servidor y editar hosts.')}</div>}>
                    <div class="flex flex-col gap-2.5">
                      <Show when={!localStatus()?.serverRunning} fallback={
                        <button class="danger-button" onClick={async () => {
                          try { notify(await stopCustomServer()); setConnected(false); setTimeout(refreshLocal, 600); } catch (e) { notify(errText(e), true); }
                        }}><Square size={14} /> {tr('Detener servidor')}</button>
                      }>
                        <button class="primary-button" disabled={!localStatus()?.hasCustomBuild || buildingServer() || !!localStatus()?.busy} onClick={async () => {
                          try { notify(await startCustomServer()); setTimeout(refreshLocal, 1200); } catch (e) { notify(errText(e), true); }
                        }}><Play size={14} /> {tr('Iniciar GlupyPS.Server')}</button>
                      </Show>
                      <div class="flex gap-2">
                        <input class="input-field w-36" value={activatorIp()} onInput={(e) => setActivatorIp(e.currentTarget.value)} placeholder="127.0.0.1" />
                        <button class="secondary-button flex-1" onClick={async () => {
                          try { notify(await activateGlupyps(activatorIp())); await refreshLocal(); } catch (e) { notify(errText(e), true); }
                        }}><Zap size={14} /> {tr('Activar (hosts + certificado)')}</button>
                        <button class="quiet-button" title={tr('Restaurar hosts')} onClick={async () => {
                          try { notify(await deactivateGlupyps()); await refreshLocal(); } catch (e) { notify(errText(e), true); }
                        }}><RotateCcw size={13} /></button>
                      </div>
                    </div>
                  </Show>
                </section>

                <section class="surface-card p-5">
                  <CardHead icon={KeyRound} tone="steel" title={tr('Sesión GM')} caption={tr('Inicia sesión para editar jugadores, trajes, eventos y misiones. No hace falta para jugar.')} />
                  <Show when={!connected()} fallback={
                    <div class="flex flex-col gap-2.5">
                      <div class="grid grid-cols-2 gap-2.5">
                        <div class="metric-tile"><span>{tr('Usuario')}</span><b>{loginUser()}</b></div>
                        <div class="metric-tile"><span>{tr('Jugadores')}</span><b>{fmt(stats()?.playerCount)}</b></div>
                      </div>
                      <div class="flex gap-2">
                        <button class="secondary-button flex-1" onClick={() => switchTab('accounts')}><Users size={14} /> {tr('Ir a Cuentas')}</button>
                        <button class="quiet-button" onClick={handleLogout}><LogOut size={13} /> {tr('Cerrar sesión')}</button>
                      </div>
                    </div>
                  }>
                    <form class="flex flex-col gap-2.5" onSubmit={handleLogin}>
                      <label class="field-label">{tr('URL del Servidor')}
                        <input class="input-field" value={baseUrl()} onInput={(e) => setBaseUrl(e.currentTarget.value)} />
                      </label>
                      <div class="grid grid-cols-2 gap-2.5">
                        <label class="field-label">{tr('Usuario Admin')}
                          <input class="input-field" value={loginUser()} onInput={(e) => setLoginUser(e.currentTarget.value)} />
                        </label>
                        <label class="field-label">{tr('Contraseña')}
                          <input class="input-field" type="password" value={loginPass()} onInput={(e) => setLoginPass(e.currentTarget.value)} />
                        </label>
                      </div>
                      <button class="primary-button" type="submit" disabled={busy()}><KeyRound size={14} /> {tr('Iniciar sesión')}</button>
                      <p class="text-[11px] text-ice-500">{tr('Cuenta inicial: admin / admin1234 · Luego puedes crear tus propias cuentas GM en Cuentas.')}</p>
                    </form>
                  </Show>
                </section>
              </div>

              <section class="surface-card mb-5 p-5">
                <CardHead
                  icon={GitBranch}
                  tone="steel"
                  title={tr('Actualizaciones y compilación')}
                  caption={tr('El servidor se compila e instala en AppData; no hace falta .NET instalado en el equipo.')}
                >
                  <div class="flex items-center gap-2">
                    <Show when={updateInfo()} fallback={<span class="tiny-chip muted-chip">{tr('Comprobando...')}</span>}>
                      <Show when={updateInfo()!.error}>
                        <span class="tiny-chip crimson-chip">{tr('Sin conexión')}</span>
                      </Show>
                      <Show when={updateInfo()!.emptyRepo}>
                        <span class="tiny-chip muted-chip">{tr('Sin commits')}</span>
                      </Show>
                      <Show when={!updateInfo()!.error && !updateInfo()!.emptyRepo}>
                        <Show when={updateInfo()!.updateAvailable} fallback={<span class="tiny-chip muted-chip">{tr('Al día')}</span>}>
                          <span class="tiny-chip">{tr('Actualización disponible')}</span>
                        </Show>
                      </Show>
                    </Show>
                    <button
                      class="quiet-button"
                      title={tr('Buscar actualizaciones')}
                      disabled={checkingUpdate() || buildingServer()}
                      onClick={() => void checkForUpdates()}
                    >
                      <RefreshCw size={13} class={checkingUpdate() ? 'animate-spin' : ''} /> {tr('Buscar actualizaciones')}
                    </button>
                  </div>
                </CardHead>

                <div class="mb-4 grid grid-cols-1 gap-3 md:grid-cols-3">
                  <div class="metric-tile">
                    <span>{tr('Repositorio')}</span>
                    <b class="break-all !text-[11px] font-mono">{updateInfo()?.repoUrl || 'https://github.com/jhon1466/glupy-ps'}</b>
                  </div>
                  <div class="metric-tile">
                    <span>{tr('Fuente')}</span>
                    <b class="break-all !text-[11px] font-mono">{localStatus()?.sourceDir || '—'}</b>
                  </div>
                  <div class="metric-tile">
                    <span>{tr('Compilación')}</span>
                    <b class="!text-[12px]">
                      {buildingServer() || localStatus()?.busy
                        ? tr('Compilando...')
                        : localStatus()?.localCommit === 'local'
                          ? tr('Compilación local')
                          : shortSha(localStatus()?.localCommit)}
                    </b>
                  </div>
                </div>

                <Show when={updateInfo()?.error}>
                  <div class="warn-note mb-3">{updateInfo()!.error}</div>
                </Show>
                <Show when={updateInfo()?.emptyRepo}>
                  <div class="warn-note mb-3">{tr('Aún no hay commits en el repositorio. Se detectará el primero automáticamente.')}</div>
                </Show>
                <Show when={updateInfo() && !updateInfo()!.error && !updateInfo()!.emptyRepo}>
                  <div class={updateInfo()!.updateAvailable ? 'warn-note mb-3' : 'ok-note mb-3'}>
                    {updateInfo()!.updateAvailable
                      ? `${tr('Actualización disponible')} · ${shortSha(updateInfo()!.remoteSha ?? '')}`
                      : tr('Ya estás en la última versión ({sha}).', { sha: shortSha(updateInfo()!.remoteSha ?? '') })}
                  </div>
                </Show>
                <Show when={(updateInfo()?.commits.length ?? 0) > 0}>
                  <div class="mb-3 flex flex-col">
                    <For each={updateInfo()!.commits.slice(0, 3)}>
                      {(commit) => (
                        <div class={`list-row ${commit.sha === localStatus()?.localCommit ? 'done' : ''}`}>
                          <GitBranch size={13} class="text-ice-500" />
                          <div class="grow">
                            <div class="title">{commit.message || shortSha(commit.sha)}</div>
                            <div class="meta">{commit.author || 'GitHub'} · {commit.date?.slice(0, 10)} · {shortSha(commit.sha)}</div>
                          </div>
                        </div>
                      )}
                    </For>
                  </div>
                </Show>

                <div class="flex flex-wrap items-center gap-2">
                  <button
                    class="primary-button"
                    disabled={buildingServer() || localStatus()?.busy}
                    onClick={() => void buildServerAction(false)}
                  >
                    <Hammer size={14} /> {buildingServer() || localStatus()?.busy ? tr('Compilando...') : tr('Compilar servidor')}
                  </button>
                  <button
                    class="secondary-button"
                    disabled={buildingServer() || localStatus()?.busy || !updateInfo()?.remoteSha || updateInfo()?.emptyRepo || !updateInfo()?.updateAvailable}
                    onClick={() => void buildServerAction(true)}
                  >
                    <Download size={14} /> {tr('Actualizar y compilar')}
                  </button>
                  <span class="text-[11px] text-ice-500">{localStatus()?.buildStatus}</span>
                </div>
              </section>

              <section class="surface-card p-5">
                <CardHead icon={Terminal} tone="mint" title={tr('Consola del servidor')} caption={tr('{n} líneas · logs/server.log', { n: serverLogs().length })}>
                  <Show when={isTauriEnv()}>
                    <button class="quiet-button" onClick={async () => {
                      try { await openLogsDir(); } catch (e) { notify(errText(e), true); }
                    }}><FolderOpen size={13} /> {tr('Abrir logs')}</button>
                  </Show>
                  <button class="quiet-button" onClick={async () => { await clearServerLogs(); setServerLogs([]); }}>{tr('Limpiar')}</button>
                </CardHead>
                <pre ref={logBoxRef} class="command-output">
                  {serverLogs().length > 0 ? serverLogs().join('\n') : tr('Sin salida todavía. Pulsa "Iniciar GlupyPS.Server" para arrancarlo en segundo plano.')}
                </pre>
              </section>
            </Show>

            {/* ═════════ OVERVIEW ═════════ */}
            <Show when={tab() === 'overview' && connected()}>
              <PageHead title={tr('Estado del Servidor')} subtitle={tr('Métricas en tiempo real de game.db y versión de recursos')}>
                <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Resumen del servidor'), () => refreshAll())}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Actualizar')}</button>
              </PageHead>
              <div class="mb-5 grid grid-cols-4 gap-4">
                <StatCard icon={Users} label={tr('Jugadores')} value={fmt(stats()?.playerCount)} hint={tr('Hoy: {n}', { n: stats()?.todayPlayers ?? 0 })} tone="gold" />
                <StatCard icon={Swords} label={tr('Personajes / Trajes')} value={`${fmt(stats()?.charCount)} / ${fmt(stats()?.costumeCount)}`} hint="CharInfo · CostumeInfo" tone="rust" />
                <StatCard icon={Package} label={tr('Equipo / Objetos')} value={`${fmt(stats()?.equipCount)} / ${fmt(stats()?.itemCount)}`} hint={tr('Correos: {n}', { n: stats()?.mailCount ?? 0 })} tone="steel" />
                <StatCard icon={Activity} label="Uptime" value={formatUptime(stats()?.uptimeSeconds ?? 0)} hint={`v${stats()?.clientVersion ?? '2.40.16'}`} tone="mint" />
              </div>
              <div class="grid grid-cols-[1.4fr_1fr] gap-4">
                <section class="surface-card p-5">
                  <CardHead icon={Database} tone="gold" title={tr('Versiones de datos')} caption="appsettings.json" />
                  <div class="grid grid-cols-3 gap-3">
                    <div class="metric-tile"><span>ClientVersion</span><b>{stats()?.clientVersion || '—'}</b></div>
                    <div class="metric-tile"><span>GameDataVersion</span><b class="truncate">{stats()?.gameDataVersion || '—'}</b></div>
                    <div class="metric-tile"><span>AssetVersion</span><b class="truncate">{stats()?.assetVersion || '—'}</b></div>
                  </div>
                </section>
                <section class="surface-card p-5">
                  <CardHead icon={HardDrive} tone="mint" title={tr('Respaldo')} caption={tr('Copia game.db en server/backups (VACUUM INTO)')} />
                  <button class="primary-button w-full" disabled={busy()} onClick={backupDb}><HardDrive size={14} /> {tr('Respaldar game.db ahora')}</button>
                </section>
              </div>
            </Show>

            {/* ═════════ ACCOUNTS ═════════ */}
            <Show when={tab() === 'accounts' && connected()}>
              <PageHead title={tr('Cuentas y Monedas')} subtitle={tr('Jugadores de game.db y cuentas de administrador GM')}>
                <div class="seg">
                  <button class={accountsView() === 'players' ? 'on' : ''} onClick={() => setAccountsView('players')}>{tr('Jugadores')}</button>
                  <button class={accountsView() === 'admins' ? 'on' : ''} onClick={() => { setAccountsView('admins'); loadAdmins(); }}>{tr('Cuentas GM')}</button>
                </div>
                <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(accountsView() === 'admins' ? tr('Cuentas GM') : tr('Lista de jugadores'), () => accountsView() === 'admins' ? loadAdmins() : refreshAll())}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Actualizar lista')}</button>
              </PageHead>

              <Show when={accountsView() === 'admins'}>
                <div class="grid grid-cols-[360px_1fr] gap-4">
                  <section class="surface-card p-5">
                    <CardHead icon={UserPlus} tone="gold" title={tr('Crear cuenta GM')} caption={tr('Crea cuentas de administrador para iniciar sesión en GM Tools y gestionar jugadores')} />
                    <form class="flex flex-col gap-3" onSubmit={createAdminAccount}>
                      <label class="field-label">{tr('Usuario GM')}
                        <input class="input-field" placeholder="ej. jhon" value={newAdminUser()} onInput={(e) => setNewAdminUser(e.currentTarget.value)} />
                      </label>
                      <label class="field-label">{tr('Contraseña')}
                        <input class="input-field" type="password" placeholder={tr('Mínimo 4 caracteres')} value={newAdminPass()} onInput={(e) => setNewAdminPass(e.currentTarget.value)} />
                      </label>
                      <button class="primary-button" type="submit" disabled={busy()}><UserPlus size={14} /> {tr('Crear cuenta GM')}</button>
                    </form>
                  </section>

                  <section class="surface-card p-5">
                    <CardHead icon={ShieldCheck} tone="mint" title={tr('Cuentas GM registradas')} caption={tr('{n} cuentas con acceso al panel de administración', { n: admins().length })} />
                    <div class="space-y-2">
                      <For each={admins()} fallback={<div class="empty-state">{tr('Sin cuentas GM cargadas.')}</div>}>
                        {(acc) => (
                          <div class="list-row">
                            <span class="avatar !size-8 !flex-[0_0_32px]">#{acc.uid}</span>
                            <div class="grow">
                              <div class="title">{acc.userName}</div>
                              <div class="meta">{tr('Rol administrador')}: {acc.role}</div>
                            </div>
                            <button class="quiet-button" disabled={busy()} onClick={() => changeAdminPass(acc)}><KeyRound size={13} /> {tr('Clave')}</button>
                            <button class="danger-button" disabled={busy() || admins().length <= 1} onClick={() => deleteAdminAccount(acc)}><Trash2 size={13} /></button>
                          </div>
                        )}
                      </For>
                    </div>
                  </section>
                </div>
              </Show>

              <Show when={accountsView() === 'players'}>
              <div class="grid grid-cols-[300px_1fr] gap-4">
                <section class="surface-card flex max-h-[680px] flex-col overflow-hidden">
                  <div class="border-b border-white/[0.06] p-3.5">
                    <div class="flex gap-2">
                      <input class="input-field min-w-0 flex-1" placeholder={tr('Apodo, correo o UID...')} value={playerSearch()}
                        onInput={(e) => setPlayerSearch(e.currentTarget.value)} onKeyDown={(e) => e.key === 'Enter' && refreshAll()} />
                      <button class="quiet-button" onClick={() => refreshAll()}><Search size={13} /></button>
                    </div>
                    <div class="mt-2 text-[10px] text-ice-500">{tr('{n} cuentas', { n: players().length })}</div>
                  </div>
                  <div class="overflow-y-auto">
                    <For each={players()} fallback={<div class="empty-state">{tr('Sin jugadores todavía. Entra al juego una vez para crear la cuenta.')}</div>}>
                      {(p) => (
                        <button class={`account-row ${selectedUid() === p.ownerIndex ? 'selected' : ''}`} onClick={() => selectPlayer(p.ownerIndex)}>
                          <span class="avatar">{String(p.ownerIndex).slice(-3)}</span>
                          <span class="min-w-0 flex-1">
                            <b class="block truncate text-xs text-ice-100">{p.userId}</b>
                            <small class="block truncate text-[10px] text-ice-500">{p.email || tr('Cuenta local')} · UID {p.ownerIndex}</small>
                          </span>
                        </button>
                      )}
                    </For>
                  </div>
                </section>

                <Show when={selectedPlayer()} fallback={<div class="surface-card empty-state">{tr('Selecciona un jugador de la lista.')}</div>}>
                  <div class="space-y-4">
                    <section class="surface-card p-5">
                      <div class="flex items-start justify-between border-b border-white/[0.06] pb-4">
                        <div>
                          <div class="text-[10px] font-bold uppercase tracking-[.16em] text-gold-300">{tr('PERFIL')}</div>
                          <h3 class="mt-0.5 text-base font-bold text-ice-100">{editUserId() || selectedPlayer()!.userId} <span class="font-mono text-xs text-ice-500">#{selectedUid()}</span></h3>
                          <p class="mt-1 text-[11px] text-ice-500">{detailEmail() || tr('Sin correo vinculado')}</p>
                        </div>
                        <div class="flex items-center gap-2">
                          <div class="seg">
                            <button class={accountPane() === 'profile' ? 'on' : ''} onClick={() => setAccountPane('profile')}>{tr('Perfil y monedas')}</button>
                            <button class={accountPane() === 'inventory' ? 'on' : ''} onClick={() => { setAccountPane('inventory'); loadInventory(); }}>{tr('Inventario')}</button>
                          </div>
                          <button class="danger-button" onClick={deletePlayer}><Trash2 size={13} /> {tr('Eliminar')}</button>
                        </div>
                      </div>

                      <div class="mt-4 grid grid-cols-4 gap-3">
                        <div class="metric-tile"><span>{tr('Personajes')}</span><b>{playerChars().length}</b></div>
                        <div class="metric-tile"><span>{tr('Trajes')}</span><b>{detailCounts().costumes}</b></div>
                        <div class="metric-tile"><span>{tr('Equipo')}</span><b>{detailCounts().equips}</b></div>
                        <div class="metric-tile"><span>{tr('Objetos')}</span><b>{detailCounts().items}</b></div>
                      </div>

                      <Show when={accountPane() === 'profile'}>
                        <div class="mt-4 grid grid-cols-2 gap-3">
                          <label class="field-label">{tr('Apodo (UserId)')}
                            <input class="input-field" value={editUserId()} onInput={(e) => setEditUserId(e.currentTarget.value)} />
                          </label>
                          <label class="field-label">{tr('Experiencia de cuenta')}
                            <input class="input-field" type="number" value={editExp()} onInput={(e) => setEditExp(Number(e.currentTarget.value))} />
                          </label>
                        </div>
                      </Show>
                    </section>

                    <Show when={accountPane() === 'profile'}>
                      <section class="surface-card p-5">
                        <CardHead icon={Gem} tone="gold" title={tr('Monedas')} caption={tr('Edita el saldo o súmale con +; se aplica al pulsar Guardar')}>
                          <button class="primary-button" disabled={busy()} onClick={savePlayer}><Check size={14} /> {tr('Guardar cambios')}</button>
                        </CardHead>
                        <div class="grid grid-cols-3 gap-3">
                          <For each={CURRENCIES}>
                            {(c) => (
                              <label class="field-label">{tr(c.label)}
                                <div class="flex gap-1.5">
                                  <input class="input-field min-w-0 flex-1" type="number" value={wallet()[c.key] ?? 0}
                                    onInput={(e) => setWallet({ ...wallet(), [c.key]: Number(e.currentTarget.value) })} />
                                  <button class="mini-button" title={`+${c.step.toLocaleString()}`}
                                    onClick={() => setWallet({ ...wallet(), [c.key]: (wallet()[c.key] ?? 0) + c.step })}>
                                    +{c.step >= 1_000_000 ? `${c.step / 1_000_000}M` : c.step >= 1000 ? `${c.step / 1000}k` : c.step}
                                  </button>
                                </div>
                              </label>
                            )}
                          </For>
                        </div>
                      </section>
                    </Show>

                    <Show when={accountPane() === 'inventory'}>
                      <section class="surface-card p-5">
                        <CardHead icon={Package} tone="steel" title={tr('Inventario y Materiales')} caption={tr('Añade materiales, equipo UR o cualquier ítem directo al inventario')}>
                          <input class="input-field w-52" placeholder={tr('Filtrar por nombre o ID...')} value={invFilter()} onInput={(e) => setInvFilter(e.currentTarget.value)} />
                          <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Inventario'), loadInventory)}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /></button>
                        </CardHead>

                        <div class="mb-4 flex flex-wrap items-center gap-2 border-b border-white/[0.06] pb-4">
                          <button class="primary-button" disabled={busy()} onClick={() => act('/api/glupy/cheat/all-materials', { uid: uid(), count: 9999 }, loadInventory, 'Materiales añadidos')}>
                            <Sparkles size={14} /> {tr('Todos los materiales (x9999)')}
                          </button>
                          <button class="secondary-button" disabled={busy()} onClick={() => act('/api/glupy/cheat/all-equips', { uid: uid() }, loadInventory, 'Equipo UR añadido')}>
                            <Swords size={14} /> {tr('Todo el equipo UR (+9)')}
                          </button>
                          <form class="ml-auto flex flex-wrap items-center gap-1.5" onSubmit={addDirectItem}>
                            <select class="input-field !min-h-[34px] w-32 !py-1 text-xs" value={directType()} onChange={(e) => setDirectType(Number(e.currentTarget.value))}>
                              <For each={MAIL_TYPES.filter((t) => t.value > 4 && t.value !== 11)}>{(t) => <option value={t.value}>{tr(t.label)}</option>}</For>
                            </select>
                            <input class="input-field !min-h-[34px] w-20 !py-1 text-xs" type="number" min="1" placeholder="ID" value={directId()} onInput={(e) => setDirectId(Number(e.currentTarget.value))} />
                            <input class="input-field !min-h-[34px] w-20 !py-1 text-xs" type="number" min="1" placeholder="Cant." value={directCount()} onInput={(e) => setDirectCount(Number(e.currentTarget.value))} />
                            <button class="secondary-button !min-h-[34px] !py-1 text-xs" type="submit" disabled={busy()}>{tr('Añadir ítem')}</button>
                          </form>
                        </div>

                        <div class="grid grid-cols-2 gap-4">
                          <div>
                            <div class="mb-2 flex items-center justify-between gap-2 text-[10px] font-bold uppercase tracking-[.16em] text-ice-500">
                              <span>{tr('Equipo')} ({filteredEquips().length})</span>
                              <button class="danger-button" disabled={busy() || filteredEquips().length === 0} onClick={() => removeInventory([], filteredEquips())}><Trash2 size={12} /> {tr('Quitar los mostrados')}</button>
                            </div>
                            <div class="max-h-[420px] overflow-y-auto pr-1">
                              <For each={filteredEquips()} fallback={<div class="empty-state">{tr('Sin equipo')}</div>}>
                                {(e) => (
                                  <div class="list-row">
                                    <GameIcon sprite={e.icon} fallback="EQ" size={42} />
                                    <div class="grow"><div class="title">{e.name}</div><div class="meta">ID {e.id} · {tr('ranura')} {e.slotType}{e.useChar ? ` · ${tr('equipado')}` : ''}</div></div>
                                    <span class="font-mono text-[11px] font-bold text-gold-300">+{e.level}</span>
                                    <button class="danger-button" title={tr('Quitar')} aria-label={tr('Quitar')} disabled={busy() || !!e.useChar} onClick={() => removeInventory([], [e])}><Trash2 size={12} /></button>
                                  </div>
                                )}
                              </For>
                            </div>
                          </div>
                          <div>
                            <div class="mb-2 flex items-center justify-between gap-2 text-[10px] font-bold uppercase tracking-[.16em] text-ice-500">
                              <span>{tr('Objetos')} ({filteredItems().length})</span>
                              <button class="danger-button" disabled={busy() || filteredItems().length === 0} onClick={() => removeInventory(filteredItems(), [])}><Trash2 size={12} /> {tr('Quitar los mostrados')}</button>
                            </div>
                            <div class="max-h-[420px] overflow-y-auto pr-1">
                              <For each={filteredItems()} fallback={<div class="empty-state">{tr('Sin objetos')}</div>}>
                                {(i) => (
                                  <div class="list-row">
                                    <GameIcon sprite={i.icon} fallback={`T${i.type}`} size={42} />
                                    <div class="grow"><div class="title">{i.name}</div><div class="meta">{tr('Tipo')} {i.type} · ID {i.id}</div></div>
                                    <span class="font-mono text-[11px] font-bold text-gold-300">×{fmt(i.count)}</span>
                                    <button class="danger-button" title={tr('Quitar')} aria-label={tr('Quitar')} disabled={busy()} onClick={() => removeInventory([i], [])}><Trash2 size={12} /></button>
                                  </div>
                                )}
                              </For>
                            </div>
                          </div>
                        </div>
                      </section>
                    </Show>
                  </div>
                </Show>
              </div>
              </Show>
            </Show>

            {/* ═════════ CHARACTERS ═════════ */}
            <Show when={tab() === 'characters' && connected()}>
              <Show when={selectedPlayer()} fallback={<NoPlayer />}>
                <PageHead title={tr('Personajes')} subtitle={tr('Roster de {name}: nivel, HP y talento; añade o quita personajes', { name: selectedPlayer()!.userId })}>
                  <button class="primary-button" disabled={busy()} onClick={() => act('/api/glupy/cheat/all-chars', { uid: uid() }, () => selectPlayer(uid()!), 'Todos los personajes añadidos')}>
                    <UserPlus size={14} /> {tr('Añadir todos los personajes')}
                  </button>
                  <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Personajes'), () => selectPlayer(uid()!))}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Recargar')}</button>
                </PageHead>
                <div class="grid grid-cols-[1fr_1fr] gap-4">
                  <section class="surface-card flex max-h-[700px] flex-col overflow-hidden">
                    <div class="border-b border-white/[0.06] p-3.5">
                      <input class="input-field w-full" placeholder={tr('Filtrar por nombre o ID...')} value={charFilter()} onInput={(e) => setCharFilter(e.currentTarget.value)} />
                      <div class="mt-2 text-[10px] text-ice-500">{tr('{n} personajes', { n: playerChars().length })}</div>
                    </div>
                    <div class="overflow-y-auto">
                      <For each={filteredChars()} fallback={<div class="empty-state">{tr('Este jugador no tiene personajes.')}</div>}>
                        {(c) => (
                          <button class={`account-row ${selectedChar()?.invenIndex === c.invenIndex ? 'selected' : ''}`} onClick={() => pickChar(c)}>
                            <GameIcon sprite={c.face} face={c.icon} fallback={String(c.level)} size={54} />
                            <span class="min-w-0 flex-1">
                              <b class="block truncate text-xs text-ice-100">{c.name}</b>
                              <small class="block text-[10px] text-ice-500">ID {c.id} · {tr('Talento')} {c.talentLevel} · HP {fmt(c.hp)}</small>
                            </span>
                            <span class="font-mono text-xs font-bold text-gold-300">Lv.{c.level}</span>
                          </button>
                        )}
                      </For>
                    </div>
                  </section>

                  <div class="space-y-4">
                    <section class="surface-card p-5">
                      <Show when={selectedChar()} fallback={<div class="empty-state"><Swords size={20} />{tr('Elige un personaje del roster para editarlo.')}</div>}>
                        <div class="flex items-center justify-between border-b border-white/[0.06] pb-3">
                          <div class="flex items-center gap-3">
                            <GameIcon sprite={selectedChar()!.face} face={selectedChar()!.icon} fallback={String(selectedChar()!.level)} size={76} />
                            <div>
                              <div class="text-[10px] font-bold uppercase tracking-[.16em] text-gold-300">{tr('PERSONAJE')} #{selectedChar()!.id}</div>
                              <h3 class="mt-0.5 text-base font-bold text-ice-100">{selectedChar()!.name}</h3>
                            </div>
                          </div>
                          <button class="danger-button" onClick={deleteChar}><Trash2 size={13} /> {tr('Quitar')}</button>
                        </div>
                        <div class="mt-4 grid grid-cols-3 gap-3">
                          <label class="field-label">{tr('Nivel')}<input class="input-field" type="number" min="1" value={charLevel()} onInput={(e) => setCharLevel(Number(e.currentTarget.value))} /></label>
                          <label class="field-label">HP<input class="input-field" type="number" min="1" value={charHp()} onInput={(e) => setCharHp(Number(e.currentTarget.value))} /></label>
                          <label class="field-label">{tr('Talento')}<input class="input-field" type="number" min="1" value={charTalent()} onInput={(e) => setCharTalent(Number(e.currentTarget.value))} /></label>
                        </div>
                        <button class="primary-button mt-4 w-full" disabled={busy()} onClick={saveChar}><Check size={14} /> {tr('Guardar personaje')}</button>
                      </Show>
                    </section>

                    <section class="surface-card p-5">
                      <CardHead icon={UserPlus} tone="mint" title={tr('Añadir personaje')} caption={tr('Busca en el catálogo del juego y pulsa Añadir')} />
                      <div class="flex gap-2">
                        <input class="input-field min-w-0 flex-1" placeholder={tr('Nombre o ID...')} value={catalogQuery()}
                          onInput={(e) => setCatalogQuery(e.currentTarget.value)} onKeyDown={(e) => e.key === 'Enter' && searchCatalog()} />
                        <input class="input-field w-20" type="number" min="1" title={tr('Nivel')} value={newCharLevel()} onInput={(e) => setNewCharLevel(Number(e.currentTarget.value))} />
                        <input class="input-field w-20" type="number" min="1" title={tr('Talento')} value={newCharTalent()} onInput={(e) => setNewCharTalent(Number(e.currentTarget.value))} />
                        <button class="secondary-button" onClick={searchCatalog}><Search size={13} /></button>
                      </div>
                      <div class="mt-1.5 text-[10px] text-ice-500">{tr('Campos: búsqueda · nivel inicial · talento inicial')}</div>
                      <div class="mt-3 max-h-64 overflow-y-auto pr-1">
                        <For each={catalog()}>
                          {(r) => (
                            <div class="list-row">
                              <GameIcon sprite={r.face} face={r.icon} fallback={String(r.id).slice(-2)} size={48} />
                              <div class="grow"><div class="title">{r.name}</div><div class="meta">ID {r.id}</div></div>
                              <Show when={!ownedCharIds().has(r.id)} fallback={<span class="tiny-chip muted-chip">{tr('Ya lo tiene')}</span>}>
                                <button class="mini-button gold" disabled={busy()} onClick={() => addChar(r.id)}>{tr('Añadir')}</button>
                              </Show>
                            </div>
                          )}
                        </For>
                      </div>
                    </section>
                  </div>
                </div>
              </Show>
            </Show>

            {/* ═════════ COSTUMES ═════════ */}
            <Show when={tab() === 'costumes' && connected()}>
              <Show when={selectedPlayer()} fallback={<NoPlayer />}>
                <PageHead title={tr('Trajes y Skins')} subtitle={tr('Trajes de {name} y skins prestige / especiales', { name: selectedPlayer()!.userId })}>
                  <button class="primary-button" disabled={busy()} onClick={() => act('/api/glupy/cheat/all-costumes-max', { uid: uid() }, loadCostumes, 'Todos los trajes +5 añadidos')}>
                    <Shirt size={14} /> {tr('Todos los trajes (+5)')}
                  </button>
                  <button class="secondary-button" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/prestige-skins').then(loadCostumes)}>
                    <Sparkles size={14} /> {tr('Todas las skins')}
                  </button>
                  <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Trajes y skins'), loadCostumes)}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Recargar')}</button>
                </PageHead>
                <div class="grid grid-cols-[1.1fr_1fr] gap-4">
                  <section class="surface-card p-5">
                    <CardHead icon={Shirt} tone="gold" title={tr('Trajes del jugador')} caption={tr('{n} trajes', { n: costumes().length })} />
                    <div class="max-h-[620px] overflow-y-auto pr-1">
                      <For each={costumes()} fallback={<div class="empty-state">{tr('Sin trajes.')}</div>}>
                        {(c) => (
                          <div class="list-row">
                            <GameIcon sprite={c.icon} fallback={`+${c.level}`} size={52} />
                            <div class="grow"><div class="title">{c.name}</div><div class="meta">ID {c.id}{c.useChar ? ` · ${tr('en uso')}` : ''}</div></div>
                            <input class="mini-input" type="number" min="1" value={costumeLevels()[c.invenIndex] ?? c.level}
                              onInput={(e) => setCostumeLevels({ ...costumeLevels(), [c.invenIndex]: Number(e.currentTarget.value) })} />
                            <button class="mini-button" disabled={busy()} title={tr('Guardar nivel')}
                              onClick={() => act('/api/glupy/costume/update', { uid: uid(), invenIndex: c.invenIndex, level: costumeLevels()[c.invenIndex] ?? c.level }, loadCostumes)}>
                              <Check size={12} />
                            </button>
                            <button class="mini-button danger" disabled={busy()} title={tr('Eliminar traje')}
                              onClick={() => window.confirm(tr('¿Eliminar {name}?', { name: c.name })) && act('/api/glupy/costume/delete', { uid: uid(), invenIndex: c.invenIndex }, loadCostumes)}>
                              <Trash2 size={12} />
                            </button>
                          </div>
                        )}
                      </For>
                    </div>
                  </section>

                  <div class="space-y-4">
                    <section class="surface-card p-5">
                      <CardHead icon={Shirt} tone="mint" title={tr('Añadir traje')} caption={tr('{n} trajes disponibles que aún no tiene', { n: filteredCostumeOptions().length })} />
                      <input class="input-field mb-2 w-full" placeholder={tr('Filtrar por personaje, traje o ID...')} value={costumeFilter()} onInput={(e) => { setCostumeFilter(e.currentTarget.value); setNewCostumeId(0); }} />
                      <div class="flex gap-2">
                        <select class="input-field min-w-0 flex-1" value={newCostumeId()} onChange={(e) => setNewCostumeId(Number(e.currentTarget.value))}>
                          <For each={filteredCostumeOptions().slice(0, 300)}>{(o) => <option value={o.id}>{o.name} (#{o.id})</option>}</For>
                        </select>
                        <input class="input-field w-20" type="number" min="1" title={tr('Nivel')} value={newCostumeLevel()} onInput={(e) => setNewCostumeLevel(Number(e.currentTarget.value))} />
                        <button class="primary-button" disabled={busy() || filteredCostumeOptions().length === 0} onClick={addCostume}>{tr('Añadir')}</button>
                      </div>
                      <button class="quick-row mt-3" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/all-costumes').then(loadCostumes)}>
                        <Sparkles size={15} class="text-gold-300" /> {tr('Añadir todos los trajes normales (y los personajes que falten)')}
                      </button>
                    </section>

                    <section class="surface-card p-5">
                      <CardHead icon={Gem} tone="rust" title={tr('Skins prestige / especiales')} caption={tr('{n} desbloqueadas', { n: prestigeSkins().length })} />
                      <div class="max-h-60 overflow-y-auto pr-1">
                        <For each={prestigeSkins()} fallback={<div class="empty-state">{tr('Sin skins.')}</div>}>
                          {(s) => (
                            <div class={`list-row ${s.isSet ? 'current' : ''}`}>
                              <div class="grow"><div class="title">{s.name}</div><div class="meta">{tr('Traje')} {s.costumeId} · {tr('diseño')} {s.designId}</div></div>
                              <Show when={s.isSet}
                                fallback={<button class="mini-button" disabled={busy()} onClick={() => act('/api/glupy/prestige/set', { uid: uid(), costumeId: s.costumeId, designId: s.designId, isSet: true }, loadCostumes)}>{tr('Equipar')}</button>}>
                                <button class="mini-button" disabled={busy()} onClick={() => act('/api/glupy/prestige/unset', { uid: uid(), index: s.index }, loadCostumes)}>{tr('Quitar')}</button>
                              </Show>
                              <button class="mini-button danger" disabled={busy()} onClick={() => act('/api/glupy/prestige/delete', { uid: uid(), index: s.index }, loadCostumes)}><Trash2 size={12} /></button>
                            </div>
                          )}
                        </For>
                      </div>
                      <div class="mt-3 border-t border-white/[0.06] pt-3">
                        <div class="mb-2 flex items-center justify-between">
                          <div class="seg">
                            <button class={skinKind() === 'prestige' ? 'on' : ''} onClick={() => { setSkinKind('prestige'); setNewSkinKey(''); }}>{tr('Prestige')} ({prestigeOptions().length})</button>
                            <button class={skinKind() === 'special' ? 'on' : ''} onClick={() => { setSkinKind('special'); setNewSkinKey(''); }}>{tr('Especiales')} ({specialOptions().length})</button>
                          </div>
                          <label class="flex cursor-pointer items-center gap-2 text-[11px] text-ice-300">
                            <input type="checkbox" class="accent-[#f2c45a]" checked={newSkinEquip()} onChange={(e) => setNewSkinEquip(e.currentTarget.checked)} /> {tr('Equipar')}
                          </label>
                        </div>
                        <div class="flex gap-2">
                          <select class="input-field min-w-0 flex-1" value={newSkinKey()} onChange={(e) => setNewSkinKey(e.currentTarget.value)}>
                            <For each={skinChoices()}>{(o) => <option value={`${o.costumeId}|${o.designId}`}>{o.name}</option>}</For>
                          </select>
                          <button class="primary-button" disabled={busy() || skinChoices().length === 0} onClick={addSkin}>{tr('Añadir')}</button>
                        </div>
                        <button class="quick-row mt-3" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/prestige-skins').then(loadCostumes)}>
                          <Sparkles size={15} class="text-rust-300" /> {tr('Desbloquear todas las skins prestige')}
                        </button>
                      </div>
                    </section>
                  </div>
                </div>
              </Show>
            </Show>

            {/* ═════════ OPERATIONS ═════════ */}
            <Show when={tab() === 'operations' && connected()}>
              <Show when={selectedPlayer()} fallback={<NoPlayer />}>
                <PageHead title={tr('Operaciones y Correo')} subtitle={tr('Trucos de cuenta, MaxAccount y envío de recompensas a #{id}', { id: uid() ?? '' })} />
                <div class="mb-4 grid grid-cols-2 gap-4">
                  <section class="surface-card p-5">
                    <CardHead icon={Sparkles} tone="gold" title={tr('Acciones rápidas')} caption={tr('Aplican al jugador seleccionado')}>
                      <span class="tiny-chip">01</span>
                    </CardHead>
                    <div class="grid grid-cols-2 gap-2">
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/all-chars')}><UserPlus size={15} class="text-mint-300" /> {tr('Todos los personajes')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/all-costumes-max')}><Shirt size={15} class="text-gold-300" /> {tr('Todos los trajes (+5)')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => act('/api/glupy/cheat/all-materials', { uid: uid(), count: 9999 })}><Package size={15} class="text-gold-300" /> {tr('Todos los materiales (x9999)')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/all-equips')}><Swords size={15} class="text-rust-300" /> {tr('Todo el equipo UR (+9)')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/friendship')}><Heart size={15} class="text-rust-300" /> {tr('Amistad al nivel 10')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/dating')}><Heart size={15} class="text-gold-300" /> {tr('Desbloquear todas las citas')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/unlock-content')}><Wand2 size={15} class="text-mint-300" /> {tr('Abrir contenidos independientes')}</button>
                      <button class="quick-row" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/prestige-skins')}><Gem size={15} class="text-rust-300" /> {tr('Todas las skins prestige')}</button>
                      <button class="quick-row col-span-2" disabled={busy()} onClick={() => cheat('/api/glupy/cheat/clear-tickets')}><Ticket size={15} class="text-ice-300" /> {tr('Limpiar tickets de función rotos')}</button>
                    </div>
                    <div class="warn-note mt-3"><Shield size={14} class="mt-0.5 shrink-0" />{tr('Sal del juego a la pantalla de título antes de aplicar cambios masivos; después vuelve a iniciar sesión.')}</div>
                  </section>

                  <section class="surface-card p-5">
                    <CardHead icon={Crown} tone="rust" title={tr('Maxear cuenta (MaxAccount)')} caption={tr('Nativo en GlupyPS.Server con respaldo automático previo')}>
                      <span class="tiny-chip">02</span>
                    </CardHead>
                    <div class="grid grid-cols-2 gap-2">
                      <For each={MAX_SCOPES}>
                        {(s) => (
                          <button class={`scope-card ${s.scope === 'all' ? 'all' : ''}`} disabled={busy()} onClick={() => maxAccount(s.scope, tr(s.label))}>
                            <b>{tr(s.label)}</b><span>{tr(s.desc)}</span>
                          </button>
                        )}
                      </For>
                    </div>
                    <Show when={maxOutput()}>
                      <pre class="command-output mt-3 !min-h-0">{maxOutput()}</pre>
                    </Show>
                  </section>
                </div>

                <div class="grid grid-cols-2 gap-4">
                  <section class="surface-card p-5">
                    <CardHead icon={Mail} tone="steel" title={tr('Enviar correo con recompensa')} caption={tr('Llega al buzón del juego y caduca en 30 días')}>
                      <span class="tiny-chip">03</span>
                    </CardHead>
                    <form class="space-y-3" onSubmit={sendMail}>
                      <label class="field-label">{tr('Título')}<input class="input-field" value={mailTitle()} onInput={(e) => setMailTitle(e.currentTarget.value)} /></label>
                      <label class="field-label">{tr('Mensaje')}<textarea class="input-field !min-h-[64px] py-2" value={mailMsg()} onInput={(e) => setMailMsg(e.currentTarget.value)} /></label>
                      <div class="grid grid-cols-[1.4fr_1fr_1fr] gap-2.5">
                        <label class="field-label">{tr('Tipo')}
                          <select class="input-field" value={mailType()} onChange={(e) => setMailType(Number(e.currentTarget.value))}>
                            <For each={MAIL_TYPES}>{(t) => <option value={t.value}>{tr(t.label)}</option>}</For>
                            <Show when={!MAIL_TYPES.some((t) => t.value === mailType())}><option value={mailType()}>{tr('Tipo')} {mailType()}</option></Show>
                          </select>
                        </label>
                        <label class="field-label">{tr('ID de ítem')}<input class="input-field" type="number" value={mailItemId()} onInput={(e) => setMailItemId(Number(e.currentTarget.value))} /></label>
                        <label class="field-label">{tr('Cantidad')}<input class="input-field" type="number" min="1" value={mailCount()} onInput={(e) => setMailCount(Number(e.currentTarget.value))} /></label>
                      </div>
                      <button class="primary-button w-full" type="submit" disabled={busy()}><Mail size={14} /> {tr('Enviar correo')}</button>
                    </form>
                  </section>

                  <section class="surface-card p-5">
                    <CardHead icon={Search} tone="mint" title={tr('Buscador de ítems')} caption={tr('Pulsa un resultado para usarlo en el correo')}>
                      <span class="tiny-chip">04</span>
                    </CardHead>
                    <div class="flex gap-2">
                      <select class="input-field w-32" value={itemQueryType()} onChange={(e) => setItemQueryType(e.currentTarget.value)}>
                        <option value="">{tr('Todos')}</option>
                        <For each={MAIL_TYPES.filter((t) => t.value > 4)}>{(t) => <option value={t.value}>{tr(t.label)}</option>}</For>
                      </select>
                      <input class="input-field min-w-0 flex-1" placeholder={tr('Nombre o ID...')} value={itemQuery()}
                        onInput={(e) => setItemQuery(e.currentTarget.value)} onKeyDown={(e) => e.key === 'Enter' && searchItems()} />
                      <button class="secondary-button" onClick={searchItems}><Search size={13} /></button>
                    </div>
                    <div class="mt-3 max-h-[260px] overflow-y-auto pr-1">
                      <For each={itemResults()} fallback={<div class="empty-state">{tr('Escribe un nombre o ID y pulsa Enter.')}</div>}>
                        {(it) => (
                          <button class="quick-row mb-1.5 justify-between" onClick={() => {
                            if (it.type !== undefined) setMailType(it.type);
                            setMailItemId(it.id);
                            notify(tr('Seleccionado: {name}', { name: it.name }));
                          }}>
                            <span class="flex min-w-0 items-center gap-2">
                              <GameIcon sprite={it.icon} fallback={`T${it.type ?? '-'}`} size={34} />
                              <span class="truncate">{it.name}</span>
                            </span>
                            <span class="shrink-0 font-mono text-[10px] text-gold-300">T{it.type ?? '-'} · #{it.id}</span>
                          </button>
                        )}
                      </For>
                    </div>
                  </section>
                </div>
              </Show>
            </Show>

            {/* ═════════ EVENTS ═════════ */}
            <Show when={tab() === 'events' && connected()}>
              <PageHead title={tr('Eventos y Gacha')} subtitle={tr('Programa eventos, banners de gacha y caza de monstruos para todo el servidor')}>
                <label class="flex items-center gap-2 text-[11px] text-ice-300">{tr('Duración (días)')}
                  <input class="mini-input" type="number" min="1" max="365" value={durationDays()} onInput={(e) => setDurationDays(Math.max(1, Number(e.currentTarget.value) || 30))} />
                </label>
                <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Eventos y gacha'), loadSchedule)}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Recargar')}</button>
              </PageHead>

              <div class="grid grid-cols-[1.15fr_1fr] gap-4">
                <section class="surface-card p-5">
                  <CardHead icon={CalendarDays} tone="gold" title={tr('Eventos')} caption={tr('{n} eventos en los datos del juego', { n: events().length })}>
                    <button class="primary-button" disabled={busy()} onClick={() => act('/api/glupy/schedule/events/activate', { durationDays: durationDays() }, loadSchedule)}>
                      <Zap size={14} /> {tr('Activar configurados')}
                    </button>
                  </CardHead>
                  <input class="input-field mb-3 w-full" placeholder={tr('Filtrar por nombre o ID...')} value={eventFilter()} onInput={(e) => setEventFilter(e.currentTarget.value)} />
                  <div class="max-h-[560px] overflow-y-auto pr-1">
                    <For each={filteredEvents()} fallback={<div class="empty-state">{tr('Sin eventos.')}</div>}>
                      {(ev) => (
                        <div class={`list-row ${ev.configured ? 'done' : ''}`}>
                          <div class="grow">
                            <div class="title">{ev.name}</div>
                            <div class="meta">{tr('Tipo')} {ev.eventType} · ID {ev.eventId} · {tr('sub')} {ev.eventSubId}</div>
                          </div>
                          <Show when={ev.configured}><span class="tiny-chip">{tr('Configurado')}</span></Show>
                          <button class="mini-button" disabled={busy()} onClick={() => act('/api/glupy/schedule/events/configure',
                            { eventType: ev.eventType, eventId: ev.eventId, eventSubId: ev.eventSubId, durationDays: durationDays() }, loadSchedule)}>
                            {tr('Programar')}
                          </button>
                        </div>
                      )}
                    </For>
                  </div>
                </section>

                <div class="space-y-4">
                  <section class="surface-card p-5">
                    <CardHead icon={Dices} tone="rust" title={tr('Banners de gacha')} caption={tr('Los permanentes siempre están activos')} />
                    <div class="max-h-[340px] overflow-y-auto pr-1">
                      <For each={gachas()} fallback={<div class="empty-state">{tr('Sin banners.')}</div>}>
                        {(g) => (
                          <div class={`list-row ${g.enabled ? 'done' : ''}`}>
                            <div class="grow">
                              <div class="title">{g.name}</div>
                              <div class="meta">
                                #{g.rowId} · {g.type === 1 ? tr('Personajes') : tr('Equipo')}
                                {g.enabled && g.endTime ? ` · ${tr('hasta')} ${new Date(g.endTime).toLocaleDateString()}` : ''}
                              </div>
                            </div>
                            <Show when={g.permanent} fallback={
                              <Show when={g.enabled} fallback={
                                <button class="mini-button gold" disabled={busy()} onClick={() => act('/api/glupy/schedule/gacha/activate', { id: g.rowId, durationDays: durationDays() }, loadSchedule)}>{tr('Activar')}</button>
                              }>
                                <button class="mini-button danger" disabled={busy()} onClick={() => act('/api/glupy/schedule/gacha/disable', { id: g.rowId }, loadSchedule)}>{tr('Desactivar')}</button>
                              </Show>
                            }>
                              <span class="tiny-chip muted-chip">{tr('Permanente')}</span>
                            </Show>
                          </div>
                        )}
                      </For>
                    </div>
                  </section>

                  <section class="surface-card p-5">
                    <CardHead icon={Skull} tone="steel" title={tr('Caza de monstruos')} caption={tr('Activa una temporada de caza')} />
                    <select class="input-field w-full" value={huntId()} onChange={(e) => setHuntId(Number(e.currentTarget.value))}>
                      <For each={hunts()}>{(h) => <option value={h.id}>{h.name} (#{h.id} · {tr('monstruo')} {h.monsterId})</option>}</For>
                    </select>
                    <div class="mt-2.5 flex items-end gap-2">
                      <label class="field-label flex-1">{tr('Temporada')}
                        <input class="input-field" type="number" min="1" value={huntSeason()} onInput={(e) => setHuntSeason(Math.max(1, Number(e.currentTarget.value) || 1))} />
                      </label>
                      <button class="primary-button" disabled={busy() || !huntId()} onClick={() => act('/api/glupy/schedule/monster-hunt',
                        { id: huntId(), season: huntSeason(), durationDays: durationDays() })}>
                        <Skull size={14} /> {tr('Activar caza')}
                      </button>
                    </div>
                  </section>
                </div>
              </div>
            </Show>

            {/* ═════════ QUESTS ═════════ */}
            <Show when={tab() === 'quests' && connected()}>
              <Show when={selectedPlayer()} fallback={<NoPlayer />}>
                <PageHead title={tr('Misiones')} subtitle={tr('Progreso de la historia de {name} por pack (capítulo)', { name: selectedPlayer()!.userId })}>
                  <button class="quiet-button" disabled={refreshing()} onClick={() => runRefresh(tr('Misiones'), loadQuests)}><RefreshCw size={13} class={refreshing() ? 'animate-spin' : ''} /> {tr('Recargar')}</button>
                </PageHead>
                <div class="grid grid-cols-[300px_1fr] gap-4">
                  <section class="surface-card max-h-[700px] space-y-2 overflow-y-auto p-3.5">
                    <For each={packs()} fallback={<div class="empty-state">{tr('Sin packs.')}</div>}>
                      {(p) => (
                        <button class={`pack-tile w-full ${selectedPackId() === p.packId ? 'selected' : ''}`} onClick={() => setSelectedPackId(p.packId)}>
                          <div class="flex items-center justify-between gap-2">
                            <b class="truncate text-xs text-ice-100">{p.name}</b>
                            <span class={`tiny-chip ${p.isComplete ? '' : 'muted-chip'}`}>
                              {p.isComplete ? tr('Completo') : p.started ? `${p.clearedCount}/${p.totalQuests}` : tr('Sin empezar')}
                            </span>
                          </div>
                          <div class={`progress mt-2 ${p.isComplete ? 'complete' : ''}`}>
                            <i style={{ width: `${p.isComplete ? 100 : p.totalQuests ? Math.round((p.clearedCount * 100) / p.totalQuests) : 0}%` }} />
                          </div>
                        </button>
                      )}
                    </For>
                  </section>

                  <section class="surface-card p-5">
                    <Show when={selectedPack()} fallback={<div class="empty-state">{tr('Elige un pack.')}</div>}>
                      {(p) => (
                        <>
                          <CardHead icon={BookOpen} tone="gold" title={p().name}
                            caption={tr('Pack {id} · {done}/{total} misiones', { id: p().packId, done: p().clearedCount, total: p().totalQuests })}>
                            <button class="danger-button" disabled={busy() || !p().started}
                              onClick={() => window.confirm(tr('¿Reiniciar el pack {id}? Se borra su progreso.', { id: p().packId })) && questAction('/api/glupy/quests/reset-pack', p().packId)}>
                              <RotateCcw size={13} /> {tr('Reiniciar')}
                            </button>
                            <button class="primary-button" disabled={busy() || p().isComplete} onClick={() => questAction('/api/glupy/quests/complete-pack', p().packId)}>
                              <Check size={14} /> {tr('Completar pack')}
                            </button>
                          </CardHead>
                          <div class="max-h-[600px] overflow-y-auto pr-1">
                            <For each={p().quests} fallback={<div class="empty-state">{tr('Sin datos de misiones para este pack.')}</div>}>
                              {(q) => (
                                <div class={`list-row ${q.cleared ? 'done' : q.current ? 'current' : ''}`}>
                                  <span class="avatar !size-7 !flex-[0_0_28px]">{q.id}</span>
                                  <div class="grow">
                                    <div class="title">{q.name}</div>
                                    <div class="meta">{tr('Condición')} {q.conditionType} × {q.conditionCount}</div>
                                  </div>
                                  <Show when={!q.cleared} fallback={<span class="tiny-chip">{tr('Hecha')}</span>}>
                                    <button class="mini-button" disabled={busy() || !p().started}
                                      title={!p().started ? tr('El pack aún no está empezado') : ''}
                                      onClick={() => questAction('/api/glupy/quests/complete-quest', p().packId, q.id)}>
                                      {q.current ? tr('Completar actual') : tr('Marcar hecha')}
                                    </button>
                                  </Show>
                                </div>
                              )}
                            </For>
                          </div>
                        </>
                      )}
                    </Show>
                  </section>
                </div>
              </Show>
            </Show>
          </div>
        </div>

        <Show when={toast()}>
          <div class={`toast ${toast()!.error ? 'toast-error' : ''}`}>
            <span class="toast-icon">{toast()!.error ? <X size={13} /> : <Check size={13} />}</span>
            <span class="flex-1">{toast()!.msg}</span>
          </div>
        </Show>
      </main>
    </div>
  );
}
