import rawIconMap from './data/iconMap.json';

const ICON_MAP = rawIconMap as Record<string, string>;

export function resolveIconUrl(sprite?: string | null, fallbackSprite?: string | null): string | null {
  for (const raw of [sprite, fallbackSprite]) {
    if (!raw) continue;
    const key = raw.trim().toLowerCase().replace(/\.png$/i, '');
    if (!key) continue;
    if (ICON_MAP[key]) return ICON_MAP[key];
    // Try stripping common numeric suffixes if present
    const stripped = key.replace(/_\d+$/, '');
    if (ICON_MAP[stripped]) return ICON_MAP[stripped];
  }
  return null;
}
