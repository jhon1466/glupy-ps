using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bd2.Server.Common;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Account;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model.Dto;
using Bd2.Server.iServices.Account;
using Bd2.Server.iServices.Game;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace Bd2.Server.Controllers.Account;

[ApiController]
[Route("api/glupy")]
[Authorize(AuthenticationSchemes = "Bearer")]
public class GlupyAdminController : ControllerBase
{
	private static readonly DateTime StartedAtUtc = DateTime.UtcNow;

	private readonly IAdminService _adminService;
	private readonly ISqlSugarClient _db;
	private readonly IContentUnlockService _contentUnlockService;
	private readonly IWebHostEnvironment _env;

	public GlupyAdminController(
		IAdminService adminService,
		ISqlSugarClient db,
		IContentUnlockService contentUnlockService,
		IWebHostEnvironment env)
	{
		_adminService = adminService;
		_db = db;
		_contentUnlockService = contentUnlockService;
		_env = env;
	}

	[HttpPost("login")]
	[AllowAnonymous]
	public IActionResult Login([FromBody] AdminLoginDto dto)
	{
		Dictionary<string, object> res = _adminService.AdminLogin(dto);
		return Ok(res);
	}

	[HttpGet("stats")]
	public async Task<IActionResult> GetStats()
	{
		Dictionary<string, object> stats = await _adminService.GetServerStats();
		int costumeCount = await _db.Queryable<CostumeInfoDao>().CountAsync();
		stats["costumeCount"] = costumeCount;
		stats["serverName"] = "GlupyPS";
		stats["clientVersion"] = AppSettings.app("ClientVersion") ?? "2.34.13";
		stats["assetVersion"] = AppSettings.app("AssetVersion") ?? "";
		stats["gameDataVersion"] = AppSettings.app("GameDataVersion") ?? "";
		stats["uptimeSeconds"] = (long)(DateTime.UtcNow - StartedAtUtc).TotalSeconds;
		return Ok(stats);
	}

	[HttpGet("players")]
	public async Task<IActionResult> GetPlayers(int page = 1, int pageSize = 50, string keyword = "")
	{
		Dictionary<string, object> res = await _adminService.GetPlayerList(page, pageSize, keyword);
		return Ok(res);
	}

	[HttpGet("player/{ownerIndex:long}")]
	public async Task<IActionResult> GetPlayerDetail(long ownerIndex)
	{
		UserInfoDao user = await _db.Queryable<UserInfoDao>()
			.Where(x => x.OwnerIndex == ownerIndex)
			.FirstAsync();
		if (user == null)
		{
			return NotFound(new { code = 404, msg = "Jugador no encontrado" });
		}

		List<CharInfoDao> chars = await _db.Queryable<CharInfoDao>()
			.Where(x => x.Uid == ownerIndex)
			.OrderBy(x => x.InvenIndex)
			.ToListAsync();
		int costumeCount = await _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == ownerIndex).CountAsync();
		int equipCount = await _db.Queryable<EquipInfoDao>().Where(x => x.Uid == ownerIndex).CountAsync();
		int itemCount = await _db.Queryable<ItemInfoDao>().Where(x => x.Uid == ownerIndex).CountAsync();
		NeonAccountDao neon = await _db.Queryable<NeonAccountDao>().Where(x => x.MemberId == ownerIndex).FirstAsync();

		var charList = chars.Select(c =>
		{
			var table = CharManager.GetCharData(c.Id);
			string name = table != null ? CharManager.GetDisplayName(table, "en") : $"Char #{c.Id}";
			return new
			{
				invenIndex = c.InvenIndex,
				id = c.Id,
				name,
				icon = IconDesignManager.GetCharIcon(c.Id),
				face = IconDesignManager.GetCharFace(c.Id),
				level = c.Level,
				hp = c.Hp,
				talentLevel = c.TalentLevel,
				useCostume = c.UseCostume,
				uniqueCharId = c.UniqueCharId
			};
		}).ToList();

		return Ok(new
		{
			code = 200,
			user,
			email = neon?.Email ?? "",
			costumeCount,
			equipCount,
			itemCount,
			chars = charList
		});
	}

	public class GlupyUpdatePlayerDto
	{
		public long OwnerIndex { get; set; }
		public string? UserId { get; set; }
		public long? Gold { get; set; }
		public long? FreeJewelry { get; set; }
		public long? Jewelry { get; set; }
		public long? Catalyst { get; set; }
		public long? Medal { get; set; }
		public long? EvilCastleCoin { get; set; }
		public long? Mileage { get; set; }
		public long? HopePowder { get; set; }
		public int? FreeHuntingAp { get; set; }
		public int? BonusHuntingAp { get; set; }
		public int? PvpTicket { get; set; }
		public int? Exp { get; set; }
		public long? BlockDate { get; set; }
		public int? BlockReason { get; set; }
	}

	[HttpPost("player/update")]
	public async Task<IActionResult> UpdatePlayer([FromBody] GlupyUpdatePlayerDto dto)
	{
		UserInfoDao user = await _db.Queryable<UserInfoDao>()
			.Where(x => x.OwnerIndex == dto.OwnerIndex)
			.FirstAsync();
		if (user == null)
		{
			return NotFound(new { code = 404, msg = "Jugador no encontrado" });
		}

		if (!string.IsNullOrWhiteSpace(dto.UserId)) user.UserId = dto.UserId.Trim();
		if (dto.Gold.HasValue) user.Gold = dto.Gold.Value;
		if (dto.FreeJewelry.HasValue) user.FreeJewelry = dto.FreeJewelry.Value;
		if (dto.Jewelry.HasValue) user.Jewelry = dto.Jewelry.Value;
		if (dto.Catalyst.HasValue) user.Catalyst = dto.Catalyst.Value;
		if (dto.Medal.HasValue) user.Medal = (int)dto.Medal.Value;
		if (dto.EvilCastleCoin.HasValue) user.EvilCastleCoin = (int)dto.EvilCastleCoin.Value;
		if (dto.Mileage.HasValue) user.Mileage = (int)dto.Mileage.Value;
		if (dto.HopePowder.HasValue) user.HopePowder = (int)dto.HopePowder.Value;
		if (dto.FreeHuntingAp.HasValue) user.FreeHuntingAp = dto.FreeHuntingAp.Value;
		if (dto.BonusHuntingAp.HasValue) user.BonusHuntingAp = dto.BonusHuntingAp.Value;
		if (dto.PvpTicket.HasValue) user.PvpTicket = dto.PvpTicket.Value;
		if (dto.Exp.HasValue) user.Exp = dto.Exp.Value;
		if (dto.BlockDate.HasValue) user.BlockDate = dto.BlockDate.Value;
		if (dto.BlockReason.HasValue) user.BlockReason = dto.BlockReason.Value;

		await _db.Updateable(user).ExecuteCommandAsync();
		return Ok(new { code = 200, msg = "Jugador actualizado correctamente" });
	}

	[HttpPost("player/delete")]
	public async Task<IActionResult> DeletePlayer([FromBody] Dictionary<string, long> body)
	{
		if (!body.TryGetValue("ownerIndex", out long ownerIndex))
		{
			return BadRequest(new { code = 400, msg = "Falta ownerIndex" });
		}
		Dictionary<string, object> res = await _adminService.DeletePlayer(ownerIndex);
		return Ok(res);
	}

	[HttpPost("char/update")]
	public async Task<IActionResult> UpdateChar([FromBody] UpdateCharDto dto)
	{
		Dictionary<string, object> res = await _adminService.UpdateChar(dto);
		return Ok(res);
	}

	public class GlupySendMailDto
	{
		public long OwnerIndex { get; set; }
		public int Type { get; set; }
		public int ItemId { get; set; }
		public int Count { get; set; } = 1;
		public string Title { get; set; } = "GlupyPS GM";
		public string Message { get; set; } = "";
	}

	[HttpPost("mail/send")]
	public async Task<IActionResult> SendMail([FromBody] GlupySendMailDto dto)
	{
		UserInfoDao user = await _db.Queryable<UserInfoDao>()
			.Where(x => x.OwnerIndex == dto.OwnerIndex)
			.FirstAsync();
		if (user == null)
		{
			return NotFound(new { code = 404, msg = "Jugador no encontrado" });
		}

		var kind = (Bd2.Server.Common.Enums.ItemType)dto.Type;
		if (kind != Bd2.Server.Common.Enums.ItemType.Gold && kind != Bd2.Server.Common.Enums.ItemType.Jewelry && kind != Bd2.Server.Common.Enums.ItemType.FreeJewelry)
		{
			InventoryItemResolution res = InventoryItemResolver.Resolve(dto.Type, dto.ItemId);
			if (!res.IsValid)
				return BadRequest(new { code = 400, msg = $"Ítem inválido: tipo {dto.Type}, ID {dto.ItemId}" });
			if (res.Category == InventoryItemCategory.BossCostume)
				return BadRequest(new { code = 400, msg = $"No se pueden enviar apariencias de jefe por correo: {res.Name}" });
		}

		MailInfoDao mail = new MailInfoDao
		{
			Uid = user.OwnerIndex,
			Type = 2,
			MailId = 1,
			SenderText = "GlupyPS",
			TitleText = string.IsNullOrWhiteSpace(dto.Title) ? "GlupyPS GM" : dto.Title,
			MessageText = dto.Message ?? "",
			RewardExpireTime = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeMilliseconds(),
			ItemType = dto.Type,
			ItemId = dto.ItemId,
			ItemCount = dto.Count,
			IsOpen = 0,
			OpenTime = 0L,
			CreateTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			HistoryDeleteTime = 0L,
			IsCash = 0
		};
		await _db.Insertable(mail).ExecuteCommandAsync();
		return Ok(new { code = 200, msg = "Correo enviado correctamente" });
	}

	[HttpGet("search/chars")]
	public IActionResult SearchChars(string q = "", int limit = 30, string language = "en")
	{
		var all = CharManager.GetAll();
		var query = all.Select(x => new
		{
			id = x.Id,
			name = CharManager.GetDisplayName(x, language),
			icon = IconDesignManager.GetCharIcon(x.Id),
			face = IconDesignManager.GetCharFace(x.Id)
		});
		if (!string.IsNullOrWhiteSpace(q))
		{
			query = int.TryParse(q, out int id)
				? query.Where(x => x.id == id)
				: query.Where(x => x.name.Contains(q, StringComparison.OrdinalIgnoreCase));
		}
		return Ok(new { code = 200, data = query.Take(Math.Clamp(limit, 1, 100)).ToList() });
	}

	[HttpGet("search/items")]
	public IActionResult SearchItems(string q = "", int limit = 30, string language = "en", int? type = null)
	{
		if (string.IsNullOrWhiteSpace(q))
		{
			return Ok(new { code = 200, data = Array.Empty<object>() });
		}
		if (type == 11)
		{
			var costumes = CostumeManager.GetAll()
				.Where(x => x.Id.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
					|| NameTextManager.GetText(x.CostumeNameTextId, language).Contains(q, StringComparison.OrdinalIgnoreCase))
				.Take(Math.Clamp(limit, 1, 100))
				.Select(x => new
				{
					id = x.Id,
					type = 11,
					name = NameTextManager.GetText(x.CostumeNameTextId, language),
					icon = IconDesignManager.GetCostumeIcon(x.Id)
				})
				.ToList();
			return Ok(new { code = 200, data = costumes });
		}
		var items = ItemDesignManager.Search(q, Math.Clamp(limit, 1, 100), language, type)
			.Select(x => new
			{
				id = x.Item2,
				type = x.Item1,
				name = x.Item3,
				icon = IconDesignManager.GetItemIcon(x.Item1, x.Item2)
			})
			.ToList();
		return Ok(new { code = 200, data = items });
	}

	public class UidRequestDto
	{
		public long Uid { get; set; }
	}

	[HttpPost("cheat/friendship")]
	public async Task<IActionResult> MaxFriendship([FromBody] UidRequestDto dto)
	{
		List<FriendshipInfoDao> list = await _db.Queryable<FriendshipInfoDao>()
			.Where(x => x.Uid == dto.Uid)
			.ToListAsync();
		foreach (FriendshipInfoDao item in list)
		{
			item.Level = 10;
			item.Exp = 0;
		}
		if (list.Count > 0)
		{
			await _db.Updateable(list).ExecuteCommandAsync();
		}
		return Ok(new { code = 200, msg = $"Amistad al nivel 10 aplicada a {list.Count} personajes." });
	}

	[HttpPost("cheat/unlock-content")]
	public async Task<IActionResult> UnlockContent([FromBody] UidRequestDto dto)
	{
		ContentUnlockResult result = await _contentUnlockService.UnlockIndependentContentAsync(dto.Uid);
		return Ok(new { code = 200, msg = "Contenido independiente desbloqueado.", result });
	}

	[HttpGet("quests/{uid:long}")]
	public async Task<IActionResult> GetQuests(long uid)
	{
		List<QuestInfoDao> quests = await _db.Queryable<QuestInfoDao>()
			.Where(x => x.Uid == uid)
			.OrderBy(x => x.PackId)
			.ToListAsync();
		return Ok(new { code = 200, data = quests });
	}

	[HttpPost("backup")]
	public IActionResult BackupDatabase()
	{
		string dbPath = Path.Combine(_env.ContentRootPath, "game.db");
		if (!System.IO.File.Exists(dbPath))
		{
			return NotFound(new { code = 404, msg = "No se encontró game.db" });
		}
		string backupDir = Path.Combine(_env.ContentRootPath, "backups");
		Directory.CreateDirectory(backupDir);
		string fileName = $"game_glupyps_{DateTime.Now:yyyyMMdd_HHmmss}.db";
		string backupPath = Path.Combine(backupDir, fileName);

		using var conn = new SQLiteConnection($"Data Source={dbPath};Version=3;");
		conn.Open();
		using var cmd = new SQLiteCommand($"VACUUM INTO '{backupPath.Replace("'", "''")}';", conn);
		cmd.ExecuteNonQuery();

		return Ok(new { code = 200, msg = $"Respaldo creado: {fileName}", path = backupPath });
	}

	public class GlupyAdminAccountDto
	{
		public int Uid { get; set; }
		public string UserName { get; set; } = "";
		public string Password { get; set; } = "";
		public int Role { get; set; } = 1;
	}

	[HttpGet("admins")]
	public async Task<IActionResult> GetAdmins()
	{
		List<AccountDao> list = await _db.Queryable<AccountDao>()
			.OrderBy(x => x.Uid)
			.ToListAsync();
		var data = list.Select(x => new
		{
			uid = x.Uid,
			userName = x.UserName,
			role = x.Role
		}).ToList();
		return Ok(new { code = 200, data });
	}

	[HttpPost("admins/create")]
	public async Task<IActionResult> CreateAdmin([FromBody] GlupyAdminAccountDto dto)
	{
		string userName = (dto.UserName ?? "").Trim();
		string password = (dto.Password ?? "").Trim();
		if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
		{
			return BadRequest(new { code = 400, msg = "Usuario y contraseña obligatorios" });
		}
		if (password.Length < 4)
		{
			return BadRequest(new { code = 400, msg = "La contraseña debe tener al menos 4 caracteres" });
		}
		bool exists = await _db.Queryable<AccountDao>().AnyAsync(x => x.UserName == userName);
		if (exists)
		{
			return BadRequest(new { code = 400, msg = $"Ya existe una cuenta GM llamada '{userName}'" });
		}
		AccountDao acc = new AccountDao
		{
			UserName = userName,
			Password = password,
			Role = dto.Role < 1 ? 1 : dto.Role
		};
		int newUid = await _db.Insertable(acc).ExecuteReturnIdentityAsync();
		return Ok(new { code = 200, msg = $"Cuenta GM '{userName}' creada correctamente", uid = newUid });
	}

	[HttpPost("admins/password")]
	public async Task<IActionResult> UpdateAdminPassword([FromBody] GlupyAdminAccountDto dto)
	{
		string password = (dto.Password ?? "").Trim();
		if (dto.Uid <= 0 || password.Length < 4)
		{
			return BadRequest(new { code = 400, msg = "UID inválido o contraseña muy corta (mínimo 4 caracteres)" });
		}
		AccountDao acc = await _db.Queryable<AccountDao>().Where(x => x.Uid == dto.Uid).FirstAsync();
		if (acc == null)
		{
			return NotFound(new { code = 404, msg = "Cuenta GM no encontrada" });
		}
		acc.Password = password;
		await _db.Updateable(acc).UpdateColumns(x => new { x.Password }).ExecuteCommandAsync();
		return Ok(new { code = 200, msg = $"Contraseña actualizada para '{acc.UserName}'" });
	}

	[HttpPost("admins/delete")]
	public async Task<IActionResult> DeleteAdmin([FromBody] GlupyAdminAccountDto dto)
	{
		if (dto.Uid <= 0)
		{
			return BadRequest(new { code = 400, msg = "UID inválido" });
		}
		int totalAdmins = await _db.Queryable<AccountDao>().Where(x => x.Role >= 1).CountAsync();
		if (totalAdmins <= 1)
		{
			return BadRequest(new { code = 400, msg = "No puedes eliminar la última cuenta de administrador" });
		}
		AccountDao acc = await _db.Queryable<AccountDao>().Where(x => x.Uid == dto.Uid).FirstAsync();
		if (acc == null)
		{
			return NotFound(new { code = 404, msg = "Cuenta GM no encontrada" });
		}
		await _db.Deleteable<AccountDao>().Where(x => x.Uid == dto.Uid).ExecuteCommandAsync();
		return Ok(new { code = 200, msg = $"Cuenta GM '{acc.UserName}' eliminada" });
	}
}
