using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.DAO.Game;
using Bd2.Server.iServices.Game;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Controllers.Account;

/// <summary>
/// JSON GM endpoints for GlupyPS GM Tools: inventory, costumes and prestige skins,
/// account cheats, MaxAccount scopes, schedules (events / gacha / monster hunt) and quest packs.
/// Lives next to GlupyAdminController under the same api/glupy prefix and Bearer authentication.
/// </summary>
[ApiController]
[Route("api/glupy")]
[Authorize(AuthenticationSchemes = "Bearer")]
public class GlupyGmController : ControllerBase
{
	private readonly ISqlSugarClient _db;
	private readonly IScheduleAdminService _schedule;
	private readonly IGameQuestService _quests;
	private readonly IWebHostEnvironment _env;

	public GlupyGmController(ISqlSugarClient db, IScheduleAdminService schedule, IGameQuestService quests, IWebHostEnvironment env)
	{
		_db = db;
		_schedule = schedule;
		_quests = quests;
		_env = env;
	}

	private static IActionResult Done(string msg, object? extra = null) => new OkObjectResult(new { code = 200, msg, data = extra });

	private static string Clean(string text, string fallback) =>
		string.IsNullOrWhiteSpace(text) || text.StartsWith("#") ? fallback : text;

	private static string CharName(int uniqueCharId, string lang)
	{
		CharTable? c = CharManager.GetAll().FirstOrDefault(x => x.UniqueCharId == uniqueCharId);
		return c == null ? $"Char {uniqueCharId}" : CharManager.GetDisplayName(c, lang);
	}

	private static string CostumeName(int costumeId, string lang)
	{
		CostumeTable? x = CostumeManager.GetCostume(costumeId);
		if (x == null) return $"ID:{costumeId}";
		return CharName(x.UseUniqueCharId, lang) + " / " + NameTextManager.GetText(x.CostumeNameTextId, lang);
	}

	// ───────────────────────── Inventory (PlayerDetail) ─────────────────────────

	[HttpGet("player/{uid:long}/inventory")]
	public async Task<IActionResult> Inventory(long uid, string language = "en")
	{
		List<EquipInfoDao> equips = await _db.Queryable<EquipInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		List<ItemInfoDao> items = await _db.Queryable<ItemInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		return Ok(new
		{
			code = 200,
			equips = equips.Select(e =>
			{
				string name;
				try
				{
					EquipmentTable t = EquipmentManager.GetEquipmentById(e.Id);
					name = t == null ? $"ID:{e.Id}" : NameTextManager.GetText(t.ItemNameTextId, language);
				}
				catch { name = $"ID:{e.Id}"; }
				if (name.StartsWith("ID:") || name.StartsWith("#") || string.IsNullOrWhiteSpace(name))
					name = SafeItemName(10, e.Id, language);
				return new { invenIndex = e.InvenIndex, id = e.Id, name, icon = IconDesignManager.GetEquipmentIcon(e.Id), level = e.Level, slotType = e.SlotType, useChar = e.UseChar, rank = e.Rank };
			}),
			items = items.Select(i => new
			{
				invenIndex = i.InvenIndex,
				type = i.Type,
				id = i.Id,
				count = i.Count,
				name = SafeItemName(i.Type, i.Id, language),
				icon = IconDesignManager.GetItemIcon(i.Type, i.Id)
			})
		});
	}

	public class RemoveInventoryDto
	{
		public long Uid { get; set; }
		public List<long>? Items { get; set; }
		public List<long>? Equips { get; set; }
	}

	// Quita objetos y equipo. El equipo puesto o bloqueado nunca se quita. Si se quitan varios a la vez
	// se guarda antes un respaldo, y se conservan los objetos que el propio juego no deja tirar.
	[HttpPost("inventory/remove")]
	public async Task<IActionResult> RemoveInventory([FromBody] RemoveInventoryDto dto)
	{
		var itemIdx = (dto.Items ?? new List<long>()).ToHashSet();
		var equipIdx = (dto.Equips ?? new List<long>()).ToHashSet();
		if (itemIdx.Count + equipIdx.Count == 0)
			return BadRequest(new { code = 400, msg = "No hay nada que quitar" });
		bool bulk = itemIdx.Count + equipIdx.Count > 1;

		List<ItemInfoDao> items = itemIdx.Count == 0 ? new() : (await _db.Queryable<ItemInfoDao>().Where(x => x.Uid == dto.Uid).ToListAsync()).Where(x => itemIdx.Contains(x.InvenIndex)).ToList();
		List<EquipInfoDao> equips = equipIdx.Count == 0 ? new() : (await _db.Queryable<EquipInfoDao>().Where(x => x.Uid == dto.Uid).ToListAsync()).Where(x => equipIdx.Contains(x.InvenIndex)).ToList();
		int found = items.Count + equips.Count;
		if (bulk)
		{
			var keep = new HashSet<(int, int)>();
			foreach (var r in DesignDbHelper.LoadFromCommon("ResourceTable", ResourceTable.Parser)) if (r.NotTrash != 0) keep.Add((8, r.Id));
			foreach (var u in DesignDbHelper.LoadFromCommon("UseItemTable", UseItemTable.Parser)) if (u.NotTrash != 0) keep.Add((14, u.Id));
			foreach (var f in DesignDbHelper.LoadFromCommon("FoodTable", FoodTable.Parser)) if (f.NotTrash != 0) keep.Add((5, f.Id));
			items = items.Where(x => x.Type is 5 or 8 or 14 && !keep.Contains((x.Type, x.Id))).ToList();
		}
		equips = equips.Where(x => x.UseChar <= 0 && x.LockFlag == 0).ToList();
		int removed = items.Count + equips.Count, kept = found - removed;
		if (removed == 0)
			return BadRequest(new { code = 400, msg = found == 0 ? "No se encontró en el inventario" : "No se quitó nada: está equipado, bloqueado o es un objeto importante" });

		string note = "";
		if (bulk && !TryAutoBackup("remove", out note))
			return BadRequest(new { code = 400, msg = "No se quitó nada. " + note });
		_db.Ado.BeginTran();
		try
		{
			if (items.Count > 0) await _db.Deleteable(items).ExecuteCommandAsync();
			if (equips.Count > 0) await _db.Deleteable(equips).ExecuteCommandAsync();
			_db.Ado.CommitTran();
		}
		catch
		{
			_db.Ado.RollbackTran();
			throw;
		}
		return Done($"Quitados: {removed}." + (kept > 0 ? $" Conservados (equipados, bloqueados o importantes): {kept}." : "") + (note == "" ? "" : " " + note) + " Vuelve a entrar en el juego.", new { removed, kept });
	}

	private static string SafeItemName(int type, int id, string lang)
	{
		try { return ItemDesignManager.GetName(type, id, lang); } catch { return $"ID:{id}"; }
	}

	public class AddCharDto
	{
		public long OwnerIndex { get; set; }
		public int CharId { get; set; }
		public int Level { get; set; } = 1;
		public long Hp { get; set; }
		public int TalentLevel { get; set; } = 1;
	}

	[HttpPost("char/add")]
	public async Task<IActionResult> AddChar([FromBody] AddCharDto dto)
	{
		if (await _db.Queryable<CharInfoDao>().AnyAsync(x => x.Uid == dto.OwnerIndex && x.Id == dto.CharId))
			return BadRequest(new { code = 400, msg = $"El jugador ya tiene el personaje {dto.CharId}" });
		CharTable? table = CharManager.GetCharData(dto.CharId);
		if (table == null)
			return BadRequest(new { code = 400, msg = $"Personaje {dto.CharId} no existe en los datos del juego" });
		CharInfoDao added = new CharInfoDao
		{
			Uid = dto.OwnerIndex,
			Id = dto.CharId,
			Level = Math.Max(1, dto.Level),
			Hp = dto.Hp > 0 ? dto.Hp : (long)Math.Round(table.HealthValue),
			TalentLevel = Math.Max(1, dto.TalentLevel),
			TalentExp = 0,
			Exp = 0,
			CostumeId = 0,
			UseCostume = 0L,
			ExpiryTime = -32400000L,
			ConnectPotentialCostume = 0,
			UniqueCharId = table.UniqueCharId,
			SolidarityReward = 1
		};
		added.InvenIndex = await _db.Insertable(added).ExecuteReturnBigIdentityAsync();
		// Traje base: sin él, las escenas de la historia con este personaje no avanzan.
		CharCostumeFix.Ensure(_db, added);
		return Done($"Personaje {CharManager.GetDisplayName(table, "en")} añadido");
	}

	public class InvenDto
	{
		public long Uid { get; set; }
		public long InvenIndex { get; set; }
		public int Level { get; set; }
	}

	[HttpPost("char/delete")]
	public async Task<IActionResult> DeleteChar([FromBody] InvenDto dto)
	{
		int n = await _db.Deleteable<CharInfoDao>().Where(x => x.Uid == dto.Uid && x.InvenIndex == dto.InvenIndex).ExecuteCommandAsync();
		return Done(n > 0 ? "Personaje eliminado" : "No se encontró el personaje");
	}

	// ───────────────────────── Costumes & prestige skins (PlayerCostumes) ─────────────────────────

	[HttpGet("costumes/{uid:long}")]
	public async Task<IActionResult> Costumes(long uid, string language = "en")
	{
		List<CostumeInfoDao> costumes = await _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		List<PrestigeSkinInfoDao> skins = await _db.Queryable<PrestigeSkinInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		var prestige = PrestigeRows(language);
		return Ok(new
		{
			code = 200,
			costumes = costumes.OrderBy(x => x.Id).Select(c => new { invenIndex = c.InvenIndex, id = c.Id, level = c.Level, useChar = c.UseChar, name = CostumeName(c.Id, language), icon = IconDesignManager.GetCostumeIcon(c.Id) }),
			prestigeSkins = skins.Select(s => new
			{
				index = s.Index,
				costumeId = s.CostumeId,
				designId = s.CostumeDesignId,
				isSet = s.IsSet == 1,
				icon = IconDesignManager.GetCostumeIcon(s.CostumeId),
				name = prestige.FirstOrDefault(p => p.CostumeId == s.CostumeId && p.Id == s.CostumeDesignId).Name ?? CostumeName(s.CostumeId, language)
			}),
			costumeOptions = CostumeManager.GetAll()
				.Where(x => x.Id != 0 && InventoryItemResolver.Resolve(11, x.Id).Category == InventoryItemCategory.PlayerCostume)
				.OrderBy(x => x.Id)
				.Select(x => new { id = x.Id, name = CostumeName(x.Id, language), icon = IconDesignManager.GetCostumeIcon(x.Id) }),
			prestigeOptions = prestige.Where(p => p.SkinType != 1).Select(p => new { costumeId = p.CostumeId, designId = p.Id, name = p.Name }),
			specialOptions = prestige.Where(p => p.SkinType == 1).Select(p => new { costumeId = p.CostumeId, designId = p.Id, name = p.Name })
		});
	}

	private static List<(int CostumeId, int Id, int SkinType, string Name)> PrestigeRows(string lang)
	{
		return DesignDbHelper.LoadRawFromCommon("PrestigeSkinTable")
			.Select(x => ParsePrestigeSkin(x.Id, x.ProtoBuf))
			.Where(x => x.HasValue && CostumeManager.GetCostume(x.Value.CostumeId) != null)
			.Select(x => (x!.Value.CostumeId, x.Value.Id, x.Value.SkinType, CostumeName(x.Value.CostumeId, lang) + " / " + NameTextManager.GetText(x.Value.SkinNameTextId, lang)))
			.Distinct()
			.OrderBy(x => x.Item2)
			.ToList();
	}

	public class CostumeAddDto
	{
		public long Uid { get; set; }
		public int CostumeId { get; set; }
		public int Level { get; set; } = 1;
	}

	[HttpPost("costume/add")]
	public async Task<IActionResult> AddCostume([FromBody] CostumeAddDto dto)
	{
		CostumeTable? costume = CostumeManager.GetCostume(dto.CostumeId);
		if (costume == null || InventoryItemResolver.Resolve(11, dto.CostumeId).Category != InventoryItemCategory.PlayerCostume)
			return BadRequest(new { code = 400, msg = $"El traje {dto.CostumeId} no es un traje de jugador válido" });
		if (await _db.Queryable<CostumeInfoDao>().AnyAsync(x => x.Uid == dto.Uid && x.Id == dto.CostumeId))
			return BadRequest(new { code = 400, msg = "El jugador ya tiene ese traje" });
		CharInfoDao? owner = (await _db.Queryable<CharInfoDao>().Where(x => x.Uid == dto.Uid).ToListAsync())
			.FirstOrDefault(x => CharManager.GetCharData(x.Id)?.UniqueCharId == costume.UseUniqueCharId);
		await _db.Insertable(new CostumeInfoDao
		{
			Uid = dto.Uid,
			Id = dto.CostumeId,
			Level = Math.Max(0, dto.Level),
			UseChar = owner?.InvenIndex,
			SortId = 0,
			UseMyRoomCount = 0,
			PotentialId = null
		}).ExecuteCommandAsync();
		return Done($"Traje {CostumeName(dto.CostumeId, "en")} añadido");
	}

	[HttpPost("costume/update")]
	public async Task<IActionResult> UpdateCostume([FromBody] InvenDto dto)
	{
		int level = Math.Clamp(dto.Level, 0, 5);
		await _db.Updateable<CostumeInfoDao>().SetColumns(x => new CostumeInfoDao { Level = level })
			.Where(x => x.Uid == dto.Uid && x.InvenIndex == dto.InvenIndex).ExecuteCommandAsync();
		return Done("Nivel de traje actualizado (0 a 5)");
	}

	[HttpPost("costume/delete")]
	public async Task<IActionResult> DeleteCostume([FromBody] InvenDto dto)
	{
		await _db.Deleteable<CostumeInfoDao>().Where(x => x.Uid == dto.Uid && x.InvenIndex == dto.InvenIndex).ExecuteCommandAsync();
		return Done("Traje eliminado");
	}

	public class PrestigeDto
	{
		public long Uid { get; set; }
		public int CostumeId { get; set; }
		public int DesignId { get; set; }
		public bool IsSet { get; set; }
		public long Index { get; set; }
	}

	[HttpPost("prestige/set")]
	public async Task<IActionResult> SetPrestige([FromBody] PrestigeDto dto)
	{
		PrestigeSkinInfoDao row = await _db.Queryable<PrestigeSkinInfoDao>()
			.Where(x => x.Uid == dto.Uid && x.CostumeId == dto.CostumeId && x.CostumeDesignId == dto.DesignId).FirstAsync();
		int set = dto.IsSet ? 1 : 0;
		if (row != null)
		{
			await _db.Updateable<PrestigeSkinInfoDao>().SetColumns(x => new PrestigeSkinInfoDao { IsSet = set })
				.Where(x => x.Index == row.Index).ExecuteCommandAsync();
		}
		else
		{
			await _db.Insertable(new PrestigeSkinInfoDao { Uid = dto.Uid, CostumeId = dto.CostumeId, CostumeDesignId = dto.DesignId, IsSet = set }).ExecuteCommandAsync();
		}
		return Done(dto.IsSet ? "Skin añadida y equipada" : "Skin añadida");
	}

	[HttpPost("prestige/unset")]
	public async Task<IActionResult> UnsetPrestige([FromBody] PrestigeDto dto)
	{
		await _db.Updateable<PrestigeSkinInfoDao>().SetColumns(x => new PrestigeSkinInfoDao { IsSet = 0 })
			.Where(x => x.Uid == dto.Uid && x.Index == dto.Index).ExecuteCommandAsync();
		return Done("Skin desequipada");
	}

	[HttpPost("prestige/delete")]
	public async Task<IActionResult> DeletePrestige([FromBody] PrestigeDto dto)
	{
		await _db.Deleteable<PrestigeSkinInfoDao>().Where(x => x.Uid == dto.Uid && x.Index == dto.Index).ExecuteCommandAsync();
		return Done("Skin eliminada");
	}

	// ───────────────────────── Account cheats (Cheat page) ─────────────────────────

	public class UidDto
	{
		public long Uid { get; set; }
		public string? Scope { get; set; }
	}

	[HttpPost("cheat/dating")]
	public async Task<IActionResult> UnlockDating([FromBody] UidDto dto)
	{
		long uid = dto.Uid;
		var groups = new List<(int GroupId, int LastId)>();
		using (var conn = new SQLiteConnection("Data Source=" + DesignDbHelper.GetCommonDbPath() + ";Version=3;Read Only=True;"))
		{
			conn.Open();
			using var cmd = new SQLiteCommand("SELECT groupId, MAX(id) FROM DatingEpisodeTable GROUP BY groupId", conn);
			using var reader = cmd.ExecuteReader();
			while (reader.Read())
				groups.Add((Convert.ToInt32(reader[0]), Convert.ToInt32(reader[1])));
		}
		List<DatingInfoDao> existing = await _db.Queryable<DatingInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		Dictionary<int, DatingInfoDao> byGroup = existing.ToDictionary(x => x.GroupId);
		int added = 0;
		foreach (var (groupId, lastId) in groups)
		{
			if (!byGroup.TryGetValue(groupId, out DatingInfoDao? row))
			{
				await _db.Insertable(new DatingInfoDao
				{
					Uid = uid, GroupId = groupId, DatingPoint = 9999, LastClearId = lastId,
					LastMessageGroupId = 0, LastMessageId = 0, LastMessageUpdateTime = 0L
				}).ExecuteCommandAsync();
				added++;
			}
			else
			{
				row.DatingPoint = Math.Max(row.DatingPoint, 9999);
				row.LastClearId = Math.Max(row.LastClearId, lastId);
				await _db.Updateable(row).ExecuteCommandAsync();
			}
		}
		return Done($"Citas desbloqueadas: {groups.Count} grupos ({existing.Count} actualizados, {added} nuevos), avanzadas al último episodio.");
	}

	[HttpPost("cheat/all-costumes")]
	public async Task<IActionResult> AddAllCostumes([FromBody] UidDto dto)
	{
		long uid = dto.Uid;
		List<CharInfoDao> chars = await _db.Queryable<CharInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		List<int> owned = await _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == uid).Select(x => x.Id).ToListAsync();
		List<CostumeTable> missing = DesignDbHelper.LoadFromCommon("CostumeTable", CostumeTable.Parser)
			.Where(x => x.Id != 0 && !owned.Contains(x.Id) && InventoryItemResolver.Resolve(11, x.Id).Category == InventoryItemCategory.PlayerCostume)
			.ToList();
		int added = 0;
		foreach (CostumeTable costume in missing)
		{
			CharTable baseChar = CharManager.GetBaseCharData(costume.UseUniqueCharId);
			if (baseChar == null) continue;
			CharInfoDao? owner = chars.FirstOrDefault(x => CharManager.GetCharData(x.Id)?.UniqueCharId == costume.UseUniqueCharId);
			var row = new CostumeInfoDao
			{
				Uid = uid, Id = costume.Id, Level = 1,
				UseChar = owner != null && owner.UseCostume > 0 ? null : owner?.InvenIndex,
				SortId = 0, UseMyRoomCount = 0
			};
			row.InvenIndex = _db.Insertable(row).ExecuteReturnIdentity();
			added++;
			if (owner == null)
			{
				var newChar = new CharInfoDao
				{
					Uid = uid, Id = baseChar.Id, Hp = (long)Math.Round(baseChar.HealthValue), Level = 1,
					SolidarityReward = 1, TalentLevel = 1, ExpiryTime = -32400000L, UseCostume = row.InvenIndex,
					ConnectPotentialCostume = costume.SkillGroupId, UniqueCharId = baseChar.UniqueCharId
				};
				newChar.InvenIndex = _db.Insertable(newChar).ExecuteReturnIdentity();
				row.UseChar = newChar.InvenIndex;
				await _db.Updateable(row).ExecuteCommandAsync();
				chars.Add(newChar);
			}
			else if (owner.UseCostume == 0L)
			{
				owner.UseCostume = row.InvenIndex;
				row.UseChar = owner.InvenIndex;
				await _db.Updateable(owner).ExecuteCommandAsync();
				await _db.Updateable(row).ExecuteCommandAsync();
			}
		}
		return Done($"Se añadieron {added} trajes normales (y los personajes que faltaban).");
	}

	[HttpPost("cheat/prestige-skins")]
	public async Task<IActionResult> UnlockPrestigeSkins([FromBody] UidDto dto)
	{
		long uid = dto.Uid;
		int added = 0;
		foreach (DesignDbHelper.RawTableRow raw in DesignDbHelper.LoadRawFromCommon("PrestigeSkinTable"))
		{
			var skin = ParsePrestigeSkin(raw.Id, raw.ProtoBuf);
			if (!skin.HasValue || CostumeManager.GetCostume(skin.Value.CostumeId) == null) continue;
			int costumeId = skin.Value.CostumeId, designId = skin.Value.Id;
			if (await _db.Queryable<PrestigeSkinInfoDao>().AnyAsync(x => x.Uid == uid && x.CostumeId == costumeId && x.CostumeDesignId == designId)) continue;
			await _db.Insertable(new PrestigeSkinInfoDao { Uid = uid, CostumeId = costumeId, CostumeDesignId = designId, IsSet = 0 }).ExecuteCommandAsync();
			added++;
		}
		return Done($"Se desbloquearon {added} skins prestige (PrestigeSkinTable).");
	}

	[HttpPost("cheat/clear-tickets")]
	public async Task<IActionResult> ClearBrokenTickets([FromBody] UidDto dto)
	{
		long uid = dto.Uid;
		List<ItemInfoDao> list = await _db.Queryable<ItemInfoDao>()
			.Where(x => x.Uid == uid && x.Type == 19 && x.KeepFlag == 1 && x.TimeValue == 0 && x.ExpiryTime == -32400000).ToListAsync();
		if (list.Count > 0) await _db.Deleteable(list).ExecuteCommandAsync();
		return Done($"Se limpiaron {list.Count} tickets de función con formato antiguo. Vuelve a iniciar sesión en el juego.");
	}

	private static readonly Dictionary<string, string> MaxScopes = new()
	{
		["all"] = "Todo (personajes + trajes + equipo + materiales + recursos)",
		["chars"] = "Personajes (estrellas, nivel, despertar, grabado, talento)",
		["costumes"] = "Trajes (todos, nivel máx., potencial)",
		["equips"] = "Equipo (completar, mejorar, equipar)",
		["items"] = "Materiales y objetos",
		["resources"] = "Monedas y capacidad de inventario"
	};

	[HttpPost("cheat/all-chars")]
	public async Task<IActionResult> AddAllChars([FromBody] UidDto dto)
	{
		var (addedChars, addedCostumes) = await GrantAllPlayableCharsAsync(dto.Uid, maxStats: false);
		return Done($"Se añadieron {addedChars} personajes nuevos y {addedCostumes} trajes base.");
	}

	[HttpPost("cheat/all-costumes-max")]
	public async Task<IActionResult> AddAllCostumesMax([FromBody] UidDto dto)
	{
		var (addedCostumes, upgraded) = await GrantAllCostumesAsync(dto.Uid, maxLevel: true);
		return Done($"Trajes completos: {addedCostumes} añadidos y {upgraded} subidos a +5.");
	}

	public class AddMaterialsDto
	{
		public long Uid { get; set; }
		public int Count { get; set; } = 9999;
	}

	[HttpPost("cheat/all-materials")]
	public async Task<IActionResult> AddAllMaterials([FromBody] AddMaterialsDto dto)
	{
		int count = Math.Clamp(dto.Count <= 0 ? 9999 : dto.Count, 1, 999999);
		var (added, updated) = await GrantAllMaterialsAsync(dto.Uid, count);
		return Done($"Materiales e ítems aplicados (x{count}): {added} nuevos, {updated} actualizados.");
	}

	[HttpPost("cheat/all-equips")]
	public async Task<IActionResult> AddAllEquips([FromBody] UidDto dto)
	{
		int added = await GrantAllUrEquipsAsync(dto.Uid);
		return Done($"Se añadieron {added} piezas de equipamiento UR/exclusivo (+9).");
	}

	public class DirectItemDto
	{
		public long Uid { get; set; }
		public int Type { get; set; } = 8;
		public int Id { get; set; }
		public int Count { get; set; } = 100;
	}

	[HttpPost("cheat/add-item")]
	public async Task<IActionResult> AddItemDirect([FromBody] DirectItemDto dto)
	{
		if (dto.Id <= 0 || dto.Count <= 0)
			return BadRequest(new { code = 400, msg = "ID y cantidad deben ser mayores que 0" });
		ItemInfoDao? existing = await _db.Queryable<ItemInfoDao>()
			.Where(x => x.Uid == dto.Uid && x.Type == dto.Type && x.Id == dto.Id)
			.FirstAsync();
		if (existing != null)
		{
			existing.Count += dto.Count;
			await _db.Updateable(existing).UpdateColumns(x => new { x.Count }).ExecuteCommandAsync();
		}
		else
		{
			await _db.Insertable(new ItemInfoDao
			{
				Uid = dto.Uid,
				Type = dto.Type,
				Id = dto.Id,
				Count = dto.Count,
				KeepFlag = 0,
				TimeValue = 0,
				ExpiryTime = 0,
				SortId = 0,
				UseCount = 0
			}).ExecuteCommandAsync();
		}
		InventoryCapacity.Ensure(_db, dto.Uid);
		string name = SafeItemName(dto.Type, dto.Id, "en");
		return Done($"Añadido al inventario: {name} x{dto.Count}");
	}

	private async Task<(int AddedChars, int AddedCostumes)> GrantAllPlayableCharsAsync(long uid, bool maxStats)
	{
		List<CharInfoDao> chars = await _db.Queryable<CharInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		List<CostumeInfoDao> costumes = await _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		var playerCostumes = DesignDbHelper.LoadFromCommon("CostumeTable", CostumeTable.Parser)
			.Where(x => x.Id != 0 && InventoryItemResolver.Resolve(11, x.Id).Category == InventoryItemCategory.PlayerCostume)
			.GroupBy(x => x.UseUniqueCharId)
			.ToList();

		int addedChars = 0, addedCostumes = 0;
		foreach (var grp in playerCostumes)
		{
			CharTable? baseChar = CharManager.GetBaseCharData(grp.Key);
			if (baseChar == null) continue;
			CharInfoDao? existingChar = chars.FirstOrDefault(x => x.UniqueCharId == baseChar.UniqueCharId || CharManager.GetCharData(x.Id)?.UniqueCharId == baseChar.UniqueCharId);
			CostumeTable firstCostume = grp.FirstOrDefault(c => c.Id == baseChar.DefaultCostumeId) ?? grp.First();
			CostumeInfoDao? existingCostume = costumes.FirstOrDefault(c => c.Id == firstCostume.Id);

			if (existingChar == null)
			{
				long costumeIdx = existingCostume?.InvenIndex ?? 0;
				if (existingCostume == null)
				{
					var cRow = new CostumeInfoDao
					{
						Uid = uid, Id = firstCostume.Id, Level = maxStats ? 5 : 0,
						UseChar = null, SortId = 0, UseMyRoomCount = 0
					};
					cRow.InvenIndex = _db.Insertable(cRow).ExecuteReturnIdentity();
					costumeIdx = cRow.InvenIndex;
					costumes.Add(cRow);
					addedCostumes++;
					existingCostume = cRow;
				}
				var newChar = new CharInfoDao
				{
					Uid = uid, Id = baseChar.Id,
					Hp = (long)Math.Round(baseChar.HealthValue > 0 ? baseChar.HealthValue : 1000),
					Level = maxStats ? 100 : 1,
					SolidarityReward = 1,
					TalentLevel = maxStats ? 5 : 1,
					ExpiryTime = -32400000L,
					UseCostume = costumeIdx,
					ConnectPotentialCostume = firstCostume.SkillGroupId,
					UniqueCharId = baseChar.UniqueCharId
				};
				newChar.InvenIndex = _db.Insertable(newChar).ExecuteReturnIdentity();
				existingCostume.UseChar = newChar.InvenIndex;
				await _db.Updateable(existingCostume).UpdateColumns(x => new { x.UseChar }).ExecuteCommandAsync();
				chars.Add(newChar);
				addedChars++;
			}
			else if (maxStats)
			{
				existingChar.Level = Math.Max(existingChar.Level, 100);
				existingChar.TalentLevel = Math.Max(existingChar.TalentLevel, 5);
				await _db.Updateable(existingChar).UpdateColumns(x => new { x.Level, x.TalentLevel }).ExecuteCommandAsync();
			}
		}
		return (addedChars, addedCostumes);
	}

	private async Task<(int AddedCostumes, int Upgraded)> GrantAllCostumesAsync(long uid, bool maxLevel)
	{
		List<CharInfoDao> chars = await _db.Queryable<CharInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		List<CostumeInfoDao> owned = await _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		var ownedIds = owned.Select(x => x.Id).ToHashSet();
		List<CostumeTable> all = DesignDbHelper.LoadFromCommon("CostumeTable", CostumeTable.Parser)
			.Where(x => x.Id != 0 && InventoryItemResolver.Resolve(11, x.Id).Category == InventoryItemCategory.PlayerCostume)
			.ToList();
		int added = 0, upgraded = 0;
		foreach (CostumeTable costume in all)
		{
			if (ownedIds.Contains(costume.Id)) continue;
			CharTable? baseChar = CharManager.GetBaseCharData(costume.UseUniqueCharId);
			if (baseChar == null) continue;
			CharInfoDao? owner = chars.FirstOrDefault(x => CharManager.GetCharData(x.Id)?.UniqueCharId == costume.UseUniqueCharId);
			var row = new CostumeInfoDao
			{
				Uid = uid, Id = costume.Id, Level = maxLevel ? 5 : 0,
				UseChar = owner != null && owner.UseCostume > 0 ? null : owner?.InvenIndex,
				SortId = 0, UseMyRoomCount = 0
			};
			row.InvenIndex = _db.Insertable(row).ExecuteReturnIdentity();
			added++;
			if (owner == null)
			{
				var newChar = new CharInfoDao
				{
					Uid = uid, Id = baseChar.Id, Hp = (long)Math.Round(baseChar.HealthValue), Level = 1,
					SolidarityReward = 1, TalentLevel = 1, ExpiryTime = -32400000L, UseCostume = row.InvenIndex,
					ConnectPotentialCostume = costume.SkillGroupId, UniqueCharId = baseChar.UniqueCharId
				};
				newChar.InvenIndex = _db.Insertable(newChar).ExecuteReturnIdentity();
				row.UseChar = newChar.InvenIndex;
				await _db.Updateable(row).ExecuteCommandAsync();
				chars.Add(newChar);
			}
			else if (owner.UseCostume == 0L)
			{
				owner.UseCostume = row.InvenIndex;
				row.UseChar = owner.InvenIndex;
				await _db.Updateable(owner).ExecuteCommandAsync();
				await _db.Updateable(row).ExecuteCommandAsync();
			}
		}
		if (maxLevel)
		{
			upgraded = await _db.Updateable<CostumeInfoDao>()
				.SetColumns(x => new CostumeInfoDao { Level = 5 })
				.Where(x => x.Uid == uid && x.Level != 5)
				.ExecuteCommandAsync();
		}
		return (added, upgraded);
	}

	private async Task<(int Added, int Updated)> GrantAllMaterialsAsync(long uid, int count)
	{
		List<ItemInfoDao> existing = await _db.Queryable<ItemInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		var byKey = existing.GroupBy(x => (x.Type, x.Id)).ToDictionary(g => g.Key, g => g.First());

		var targets = new List<(int Type, int Id)>();
		foreach (var r in DesignDbHelper.LoadFromCommon("ResourceTable", ResourceTable.Parser))
			if (r.Id > 0) targets.Add((8, r.Id));
		foreach (var u in DesignDbHelper.LoadFromCommon("UseItemTable", UseItemTable.Parser))
			if (u.Id > 0) targets.Add((14, u.Id));
		foreach (var f in DesignDbHelper.LoadFromCommon("FoodTable", FoodTable.Parser))
			if (f.Id > 0) targets.Add((5, f.Id));

		var toInsert = new List<ItemInfoDao>();
		var toUpdate = new List<ItemInfoDao>();
		foreach (var (type, id) in targets.Distinct())
		{
			if (byKey.TryGetValue((type, id), out var row))
			{
				if (row.Count < count)
				{
					row.Count = count;
					toUpdate.Add(row);
				}
			}
			else
			{
				toInsert.Add(new ItemInfoDao
				{
					Uid = uid, Type = type, Id = id, Count = count,
					KeepFlag = 0, TimeValue = 0, ExpiryTime = 0, SortId = 0, UseCount = 0
				});
			}
		}
		if (toInsert.Count > 0) await _db.Insertable(toInsert).ExecuteCommandAsync();
		if (toUpdate.Count > 0) await _db.Updateable(toUpdate).UpdateColumns(x => new { x.Count }).ExecuteCommandAsync();
		InventoryCapacity.Ensure(_db, uid);
		return (toInsert.Count, toUpdate.Count);
	}

	private async Task<int> GrantAllUrEquipsAsync(long uid)
	{
		// Remove any broken empty-option rows first so the Gear UI never freezes
		await _db.Deleteable<EquipInfoDao>()
			.Where(x => x.Uid == uid && (x.MainOption == null || x.MainOption == "" || x.MainOption == "[]"))
			.ExecuteCommandAsync();

		var ownedIds = (await _db.Queryable<EquipInfoDao>().Where(x => x.Uid == uid).Select(x => x.Id).ToListAsync()).ToHashSet();
		var equips = DesignDbHelper.LoadFromCommon("EquipmentTable", EquipmentTable.Parser)
			.Where(e => e.Id > 0
				&& e.MainOptionGroupId.Count > 0
				&& e.Grade == 4
				&& (e.QualityType == 4 || e.PrivateUniqueCharId > 0))
			.ToList();
		var toInsert = new List<EquipInfoDao>();
		foreach (var e in equips)
		{
			if (ownedIds.Contains(e.Id)) continue;
			var mainOpts = new List<Bd2.Server.Common.Proto.Net.EquipOptionInfo>();
			foreach (int gid in e.MainOptionGroupId)
			{
				try
				{
					var opt = EquipmentManager.GetRandomEquipmentOptions(gid);
					mainOpts.Add(new Bd2.Server.Common.Proto.Net.EquipOptionInfo { GroupId = opt.GroupId, Id = opt.Id });
				}
				catch { }
			}
			if (mainOpts.Count == 0) continue;

			var subOpts = new List<Bd2.Server.Common.Proto.Net.EquipOptionInfo>();
			for (int i = 0; i < Math.Min(3, e.SubOptionGroupId.Count); i++)
			{
				try
				{
					var opt = EquipmentManager.GetRandomEquipmentOptions(e.SubOptionGroupId[i]);
					subOpts.Add(new Bd2.Server.Common.Proto.Net.EquipOptionInfo { GroupId = opt.GroupId, Id = opt.Id });
				}
				catch { }
			}

			string? privOptJson = null;
			if (e.PrivateUniqueOptionGroupId.Count > 0)
			{
				try
				{
					var opt = EquipmentManager.GetRandomEquipmentOptions(e.PrivateUniqueOptionGroupId[0]);
					privOptJson = JsonConvert.SerializeObject(new Bd2.Server.Common.Proto.Net.EquipOptionInfo { GroupId = opt.GroupId, Id = opt.Id });
				}
				catch { }
			}

			toInsert.Add(new EquipInfoDao
			{
				Uid = uid,
				Id = e.Id,
				SlotType = e.SlotType,
				Level = 9,
				Rank = "[4,4,4]",
				MainOption = JsonConvert.SerializeObject(mainOpts),
				SubOption = JsonConvert.SerializeObject(subOpts),
				PrivateOption = privOptJson,
				UseChar = 0,
				KeepFlag = 0,
				LockFlag = 0,
				SortId = 0
			});
		}
		if (toInsert.Count > 0) await _db.Insertable(toInsert).ExecuteCommandAsync();
		InventoryCapacity.Ensure(_db, uid);
		return toInsert.Count;
	}

	private async Task<string> MaxResourcesAsync(long uid)
	{
		UserInfoDao? user = await _db.Queryable<UserInfoDao>().Where(x => x.OwnerIndex == uid).FirstAsync();
		if (user == null) return "Jugador no encontrado.";
		user.Gold = Math.Max(user.Gold, 999_999_999L);
		user.FreeJewelry = Math.Max(user.FreeJewelry, 9_999_999L);
		user.Jewelry = Math.Max(user.Jewelry, 9_999_999L);
		user.Catalyst = Math.Max(user.Catalyst, 999_999L);
		user.Medal = Math.Max(user.Medal, 999_999);
		user.EvilCastleCoin = Math.Max(user.EvilCastleCoin, 999_999);
		user.Mileage = Math.Max(user.Mileage, 999_999);
		user.HopePowder = Math.Max(user.HopePowder, 999_999);
		user.FreeHuntingAp = Math.Max(user.FreeHuntingAp, 9999);
		user.BonusHuntingAp = Math.Max(user.BonusHuntingAp, 9999);
		user.PvpTicket = Math.Max(user.PvpTicket, 999);
		await _db.Updateable(user).ExecuteCommandAsync();
		return "Monedas y recursos al máximo.";
	}

	private bool TryAutoBackup(string scope, out string note)
	{
		try
		{
			string dir = Path.Combine(_env.ContentRootPath, "backups");
			Directory.CreateDirectory(dir);
			string file = Path.Combine(dir, $"game_{DateTime.Now:yyyyMMdd_HHmmss_fff}_auto_before_{scope}.db");
			using var conn = new SQLiteConnection("Data Source=" + Path.Combine(_env.ContentRootPath, "game.db") + ";Version=3;");
			conn.Open();
			using var cmd = new SQLiteCommand("VACUUM INTO '" + file.Replace("'", "''") + "'", conn);
			cmd.ExecuteNonQuery();
			note = $"Respaldo automático: {Path.GetFileName(file)}.";
			return true;
		}
		catch (Exception ex)
		{
			note = $"(Falló el respaldo automático: {ex.Message})";
			return false;
		}
	}

	[HttpPost("cheat/max-account")]
	public async Task<IActionResult> MaxAccount([FromBody] UidDto dto)
	{
		string scope = dto.Scope ?? "";
		if (!MaxScopes.TryGetValue(scope, out string? label))
			return BadRequest(new { code = 400, msg = $"Alcance inválido: {scope}" });

		TryAutoBackup(scope, out string backupNote);

		// Native C# execution (works portably without requiring external MaxAccount.exe)
		var lines = new List<string>();
		if (scope is "all" or "resources")
			lines.Add(await MaxResourcesAsync(dto.Uid));
		if (scope is "all" or "chars")
		{
			var (ac, ab) = await GrantAllPlayableCharsAsync(dto.Uid, maxStats: true);
			lines.Add($"Personajes: +{ac} nuevos, +{ab} trajes base (todos a Lv.100 / Talento 5).");
		}
		if (scope is "all" or "costumes")
		{
			var (ac, up) = await GrantAllCostumesAsync(dto.Uid, maxLevel: true);
			int skinsAdded = 0;
			foreach (DesignDbHelper.RawTableRow raw in DesignDbHelper.LoadRawFromCommon("PrestigeSkinTable"))
			{
				var skin = ParsePrestigeSkin(raw.Id, raw.ProtoBuf);
				if (!skin.HasValue || CostumeManager.GetCostume(skin.Value.CostumeId) == null) continue;
				int costumeId = skin.Value.CostumeId, designId = skin.Value.Id;
				if (await _db.Queryable<PrestigeSkinInfoDao>().AnyAsync(x => x.Uid == dto.Uid && x.CostumeId == costumeId && x.CostumeDesignId == designId)) continue;
				await _db.Insertable(new PrestigeSkinInfoDao { Uid = dto.Uid, CostumeId = costumeId, CostumeDesignId = designId, IsSet = 0 }).ExecuteCommandAsync();
				skinsAdded++;
			}
			lines.Add($"Trajes: +{ac} nuevos, {up} subidos a +5; Skins prestige/especiales: +{skinsAdded}.");
		}
		if (scope is "all" or "items")
		{
			var (ai, ui) = await GrantAllMaterialsAsync(dto.Uid, 9999);
			lines.Add($"Materiales/ítems (x9999): +{ai} nuevos, {ui} actualizados.");
		}
		if (scope is "all" or "equips")
		{
			int ae = await GrantAllUrEquipsAsync(dto.Uid);
			lines.Add($"Equipamiento UR/exclusivo (+9): +{ae} añadidos.");
		}
		string output = string.Join("\n", lines);
		return Ok(new { code = 200, msg = $"«{label}» completado. {backupNote} Vuelve a iniciar sesión en el juego.", output });
	}

	// ───────────────────────── Schedules: events, gacha, monster hunt ─────────────────────────

	[HttpGet("schedule/options")]
	public IActionResult ScheduleOptions(string language = "en")
	{
		var monsterHunts = DesignDbHelper.LoadFromCommon("MonsterHuntTable", MonsterHuntTable.Parser)
			.Where(x => x.Id > 0).OrderBy(x => x.Id)
			.Select(x =>
			{
				string name = x.BossTipLocalTextId != 0 ? NameTextManager.GetText(x.BossTipLocalTextId, language) : "";
				if (name.StartsWith("#") && x.BossTipLocalTextId != 0) name = LocalTextManager.GetText(x.BossTipLocalTextId, language);
				if (name.StartsWith("#") && x.DescTextId != 0) name = LocalTextManager.GetText(x.DescTextId, language);
				return new { id = x.Id, monsterId = x.MonsterId, packId = x.PackId, name = Clean(name, $"Monstruo {x.MonsterId}") };
			}).ToList();

		var configured = _db.Queryable<EventScheduleConfigDao>().ToList()
			.GroupBy(x => (x.EventType, x.EventId))
			.ToDictionary(g => g.Key, g => g.Select(v => v.EventSubId).Distinct().ToList());
		var events = DesignDbHelper.LoadFromCommon("EventTable", EventTable.Parser)
			.Where(x => x.EventId > 0)
			.GroupBy(x => (x.EventType, x.EventId))
			.SelectMany(g =>
			{
				List<int> subs = configured.TryGetValue(g.Key, out var v) && v.Count > 0 ? v : new List<int> { 0 };
				EventTable first = g.OrderBy(x => x.SortId).First();
				string name = NameTextManager.GetText(first.EventNameTextId, language);
				if (name.StartsWith("#") && first.EventNameTextId != 0) name = LocalTextManager.GetText(first.EventNameTextId, language);
				name = Clean(name, string.IsNullOrWhiteSpace(first.BannerResouceName) ? $"Evento tipo {g.Key.EventType}" : first.BannerResouceName);
				return subs.Select(sub => new { eventType = g.Key.EventType, eventId = g.Key.EventId, eventSubId = sub, name, configured = configured.ContainsKey(g.Key) });
			})
			.OrderBy(x => x.name).ToList();

		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		var gachaCfg = _db.Queryable<GachaScheduleConfigDao>().ToList()
			.GroupBy(x => x.GachaGroupRowId)
			.ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.UpdatedAt).First());
		var gachas = GachaDesignManager.LoadGroups()
			.Where(x => (x.Type == 1 || x.Type == 2) && x.SortId > 0 && !string.IsNullOrWhiteSpace(x.BannerImage))
			.Select(x =>
			{
				gachaCfg.TryGetValue(x.RowId, out var cfg);
				bool enabled = x.ScheduleType == 0 || (cfg != null && cfg.Enabled == 1 && cfg.StartTime <= now && now < cfg.EndTime);
				string name = NameTextManager.GetText(x.NameTextId, language);
				if (name.StartsWith("#") && x.NameTextId != 0) name = LocalTextManager.GetText(x.NameTextId, language);
				return new
				{
					rowId = x.RowId, type = x.Type, sortId = x.SortId, enabled, permanent = x.ScheduleType == 0,
					name = Clean(name, "Banner sin nombre"), endTime = cfg?.EndTime ?? 0
				};
			})
			.OrderBy(x => x.type).ThenBy(x => x.sortId).ToList();

		return Ok(new { code = 200, monsterHunts, events, gachas });
	}

	public class ScheduleDto
	{
		public int Id { get; set; }
		public int Season { get; set; } = 1;
		public int DurationDays { get; set; } = 30;
		public int EventType { get; set; }
		public int EventId { get; set; }
		public int EventSubId { get; set; }
	}

	private IActionResult FromSchedule(ScheduleAdminResult r) =>
		r.Success ? Ok(new { code = 200, msg = r.Message, changed = r.Changed }) : BadRequest(new { code = 400, msg = r.Message });

	[HttpPost("schedule/monster-hunt")]
	public async Task<IActionResult> ActivateMonsterHunt([FromBody] ScheduleDto dto) =>
		FromSchedule(await _schedule.ActivateMonsterHuntAsync(dto.Id, dto.Season, dto.DurationDays));

	[HttpPost("schedule/events/activate")]
	public async Task<IActionResult> ActivateEvents([FromBody] ScheduleDto dto) =>
		FromSchedule(await _schedule.ActivateConfiguredEventsAsync(dto.DurationDays));

	[HttpPost("schedule/events/configure")]
	public async Task<IActionResult> ConfigureEvent([FromBody] ScheduleDto dto) =>
		FromSchedule(await _schedule.ConfigureEventAsync(dto.EventType, dto.EventId, dto.EventSubId, dto.DurationDays));

	[HttpPost("schedule/gacha/activate")]
	public async Task<IActionResult> ActivateGacha([FromBody] ScheduleDto dto) =>
		FromSchedule(await _schedule.ActivateGachaAsync(dto.Id, dto.DurationDays));

	[HttpPost("schedule/gacha/disable")]
	public async Task<IActionResult> DisableGacha([FromBody] ScheduleDto dto) =>
		FromSchedule(await _schedule.DisableGachaAsync(dto.Id));

	// ───────────────────────── Quest packs (Quests page) ─────────────────────────

	[HttpGet("quests/{uid:long}/packs")]
	public async Task<IActionResult> QuestPacks(long uid, string language = "en")
	{
		List<QuestInfoDao> rows = await _db.Queryable<QuestInfoDao>().Where(x => x.Uid == uid).ToListAsync();
		var packs = QuestManager.GetAllPackIds().Select(packId =>
		{
			QuestInfoDao? row = rows.FirstOrDefault(x => x.PackId == packId);
			List<int> cleared = ParseCleared(row?.QuestClear);
			var defs = new List<object>();
			try
			{
				for (int i = 1; i <= 99; i++)
				{
					QuestTable1 q = QuestManager.GetQuestTable(packId, i);
					if (q == null) break;
					defs.Add(new
					{
						id = q.Id,
						name = QuestTextManager.GetQuestName(packId, q, language),
						conditionType = q.ConditionType,
						conditionCount = q.ConditionCount,
						cleared = cleared.Contains(q.Id),
						current = row != null && row.QuestId == q.Id && row.IsPackComplete != 1
					});
					if (q.NextQuestId == 0) break;
				}
			}
			catch { }
			string packName;
			try { packName = PackManager.GetName(packId, language); } catch { packName = $"Pack {packId}"; }
			return new
			{
				packId,
				name = packName,
				started = row != null,
				currentQuestId = row?.QuestId ?? 0,
				isComplete = row != null && row.IsPackComplete == 1,
				clearedCount = row != null && row.IsPackComplete == 1 ? defs.Count : Math.Min(cleared.Count, defs.Count),
				totalQuests = defs.Count,
				quests = defs
			};
		}).ToList();
		return Ok(new { code = 200, data = packs });
	}

	private static List<int> ParseCleared(string? json) =>
		string.IsNullOrEmpty(json) ? new List<int>() : JsonConvert.DeserializeObject<List<int>>(json) ?? new List<int>();

	public class QuestActionDto
	{
		public long Uid { get; set; }
		public int PackId { get; set; }
		public int QuestId { get; set; }
	}

	[HttpPost("quests/complete-quest")]
	public async Task<IActionResult> CompleteQuest([FromBody] QuestActionDto dto)
	{
		QuestInfoDao row = await _db.Queryable<QuestInfoDao>().Where(x => x.Uid == dto.Uid && x.PackId == dto.PackId).FirstAsync();
		if (row == null) return BadRequest(new { code = 400, msg = "Ese pack no tiene datos de misiones para el jugador" });
		int questId = dto.QuestId > 0 ? dto.QuestId : row.QuestId;
		List<int> cleared = ParseCleared(row.QuestClear);
		if (!cleared.Contains(questId)) cleared.Add(questId);
		if (row.QuestId == questId)
		{
			QuestTable1 q = QuestManager.GetQuestTable(dto.PackId, questId);
			if (q != null && q.NextQuestId != 0) row.QuestId = q.NextQuestId;
			else row.IsPackComplete = 1;
		}
		row.QuestClear = JsonConvert.SerializeObject(cleared);
		await _db.Updateable(row).ExecuteCommandAsync();
		return Done($"Misión {questId} del pack {dto.PackId} completada");
	}

	[HttpPost("quests/complete-pack")]
	public async Task<IActionResult> CompletePack([FromBody] QuestActionDto dto)
	{
		await _quests.FastCompletePack(dto.Uid, dto.PackId);
		return Done($"Pack {dto.PackId} completado");
	}

	[HttpPost("quests/reset-pack")]
	public async Task<IActionResult> ResetPack([FromBody] QuestActionDto dto)
	{
		// Se vacía en vez de borrarse: sin su fila, el juego se cierra al entrar en el capítulo.
		await _db.Updateable<QuestInfoDao>().SetColumns(x => new QuestInfoDao { QuestId = 1, QuestClear = "[]", IsPackComplete = 0 })
			.Where(x => x.Uid == dto.Uid && x.PackId == dto.PackId).ExecuteCommandAsync();
		return Done($"Pack {dto.PackId} reiniciado");
	}

	// ───────────────────────── helpers ─────────────────────────

	private static (int Id, int CostumeId, int SkinType, int SkinNameTextId)? ParsePrestigeSkin(long id, byte[] data)
	{
		int costumeId = 0, skinType = 0, nameText = 0, designId = 0, offset = 0;
		while (offset < data.Length)
		{
			ulong tag = ReadVarint(data, ref offset);
			int field = (int)(tag >> 3);
			switch ((int)(tag & 7))
			{
				case 0:
					ulong v = ReadVarint(data, ref offset);
					if (field == 1) costumeId = (int)v;
					if (field == 4) designId = (int)v;
					if (field == 9) skinType = (int)v;
					if (field == 5) nameText = (int)v;
					break;
				case 2:
					offset += (int)ReadVarint(data, ref offset);
					break;
				case 1: offset += 8; break;
				case 5: offset += 4; break;
				default: return null;
			}
		}
		if (costumeId == 0) return null;
		return (designId == 0 ? (int)id : designId, costumeId, skinType, nameText);
	}

	private static ulong ReadVarint(byte[] data, ref int offset)
	{
		ulong result = 0;
		int shift = 0;
		while (offset < data.Length)
		{
			byte b = data[offset++];
			result |= (ulong)(b & 0x7F) << shift;
			if ((b & 0x80) == 0) return result;
			shift += 7;
		}
		throw new InvalidOperationException("PrestigeSkinTable protobuf inválido");
	}
}
