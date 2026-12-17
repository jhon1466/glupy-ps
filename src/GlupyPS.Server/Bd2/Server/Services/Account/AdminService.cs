using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Bd2.Server.DAO.Account;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model.Dto;
using Bd2.Server.iServices.Account;
using EasyTool;
using Microsoft.IdentityModel.Tokens;
using SqlSugar;

namespace Bd2.Server.Services.Account;

public class AdminService : IAdminService
{
	private readonly ISqlSugarClient _db;

	public AdminService(ISqlSugarClient db)
	{
		_db = db;
	}

	public Dictionary<string, object> AdminLogin(AdminLoginDto dto)
	{
		AccountDao accountDao = _db.Queryable<AccountDao>().Single((Expression<Func<AccountDao, bool>>)((AccountDao x) => x.UserName == dto.userName));
		if (accountDao == null)
		{
			return new Dictionary<string, object>
			{
				{ "code", 400 },
				{ "msg", "La cuenta no existe" }
			};
		}
		if (accountDao.Password != dto.password)
		{
			return new Dictionary<string, object>
			{
				{ "code", 400 },
				{ "msg", "Contraseña incorrecta" }
			};
		}
		if (accountDao.Role < 1)
		{
			return new Dictionary<string, object>
			{
				{ "code", 403 },
				{ "msg", "Sin permisos de administrador" }
			};
		}
		string value = BuildAdminToken(accountDao.Uid.ToString(), accountDao.UserName, accountDao.Role);
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "msg", "ok" },
			{ "token", value },
			{ "userName", accountDao.UserName },
			{ "role", accountDao.Role }
		};
	}

	public async Task<Dictionary<string, object>> GetPlayerList(int page, int pageSize, string keyword)
	{
		SqlSugarScopeProvider connectionScope = ((SqlSugarScope)_db).GetConnectionScope((object)"main");
		List<NeonAccountDao> source = await connectionScope.Queryable<NeonAccountDao>().ToListAsync();
		Dictionary<long, string> emailByMemberId = Enumerable.GroupBy(
			source.Where((NeonAccountDao x) => x.MemberId > 0 && !string.IsNullOrWhiteSpace(x.Email)),
			(NeonAccountDao x) => x.MemberId).ToDictionary((IGrouping<long, NeonAccountDao> x) => x.Key, (IGrouping<long, NeonAccountDao> x) => x.First().Email);
		List<long> matchingMemberIds = (string.IsNullOrWhiteSpace(keyword) ? new List<long>() : (from x in source
			where !string.IsNullOrWhiteSpace(x.Email) && x.Email.Contains(keyword, StringComparison.OrdinalIgnoreCase)
			select x.MemberId into x
			where x > 0
			select x).Distinct().ToList());
		ISugarQueryable<UserInfoDao> query = _db.Queryable<UserInfoDao>();
		if (!string.IsNullOrWhiteSpace(keyword))
		{
			query = query.Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.UserId.Contains(keyword) || matchingMemberIds.Contains(x.OwnerIndex)));
		}
		int total = await query.CountAsync();
		List<Dictionary<string, object>> value = (await query.OrderByDescending((Expression<Func<UserInfoDao, object>>)((UserInfoDao x) => x.LoginDate)).Skip((page - 1) * pageSize).Take(pageSize)
			.ToListAsync()).Select((UserInfoDao x) => new Dictionary<string, object>
		{
			{ "ownerIndex", x.OwnerIndex },
			{ "userId", x.UserId },
			{
				"email",
				emailByMemberId.TryGetValue(x.OwnerIndex, out var value2) ? value2 : ""
			},
			{ "gold", x.Gold },
			{ "freeJewelry", x.FreeJewelry },
			{ "jewelry", x.Jewelry },
			{ "exp", x.Exp },
			{ "levelReward", x.LevelReward },
			{ "blockDate", x.BlockDate },
			{ "blockReason", x.BlockReason },
			{ "joinTime", x.JoinTime },
			{ "loginDate", x.LoginDate }
		}).ToList();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "total", total },
			{ "list", value }
		};
	}

	public async Task<Dictionary<string, object>> GetPlayerDetail(long ownerIndex)
	{
		UserInfoDao user = await _db.Queryable<UserInfoDao>().Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == ownerIndex)).FirstAsync();
		if (user == null)
		{
			return new Dictionary<string, object>
			{
				{ "code", 404 },
				{ "msg", "Jugador no encontrado" }
			};
		}
		List<CharInfoDao> chars = await _db.Queryable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == ownerIndex)).ToListAsync();
		List<EquipInfoDao> equips = await _db.Queryable<EquipInfoDao>().Where((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao x) => x.Uid == ownerIndex)).ToListAsync();
		List<ItemInfoDao> items = await _db.Queryable<ItemInfoDao>().Where((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == ownerIndex)).ToListAsync();
		List<DeckInfoDao> value = await _db.Queryable<DeckInfoDao>().Where((Expression<Func<DeckInfoDao, bool>>)((DeckInfoDao x) => x.Uid == ownerIndex)).ToListAsync();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "user", user },
			{ "chars", chars },
			{ "equips", equips },
			{ "items", items },
			{ "decks", value }
		};
	}

	public async Task<Dictionary<string, object>> UpdatePlayer(UpdatePlayerDto dto)
	{
		if (await _db.Queryable<UserInfoDao>().Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == dto.ownerIndex)).FirstAsync() == null)
		{
			return new Dictionary<string, object>
			{
				{ "code", 404 },
				{ "msg", "Jugador no encontrado" }
			};
		}
		UserInfoDao userInfoDao = new UserInfoDao
		{
			OwnerIndex = dto.ownerIndex
		};
		if (dto.gold.HasValue)
		{
			userInfoDao.Gold = dto.gold.Value;
		}
		if (dto.freeJewelry.HasValue)
		{
			userInfoDao.FreeJewelry = dto.freeJewelry.Value;
		}
		if (dto.jewelry.HasValue)
		{
			userInfoDao.Jewelry = dto.jewelry.Value;
		}
		if (dto.exp.HasValue)
		{
			userInfoDao.Exp = dto.exp.Value;
		}
		if (dto.blockDate.HasValue)
		{
			userInfoDao.BlockDate = dto.blockDate.Value;
		}
		if (dto.blockReason.HasValue)
		{
			userInfoDao.BlockReason = dto.blockReason.Value;
		}
		await _db.Updateable<UserInfoDao>(userInfoDao).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == dto.ownerIndex)).ExecuteCommandAsync();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "msg", "ok" }
		};
	}

	public async Task<Dictionary<string, object>> UpdateChar(UpdateCharDto dto)
	{
		if (await _db.Queryable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.InvenIndex == dto.invenIndex)).FirstAsync() == null)
		{
			return new Dictionary<string, object>
			{
				{ "code", 404 },
				{ "msg", "Personaje no encontrado" }
			};
		}
		CharInfoDao charInfoDao = new CharInfoDao
		{
			InvenIndex = dto.invenIndex
		};
		if (dto.level.HasValue)
		{
			charInfoDao.Level = dto.level.Value;
		}
		if (dto.hp.HasValue)
		{
			charInfoDao.Hp = dto.hp.Value;
		}
		if (dto.talentLevel.HasValue)
		{
			charInfoDao.TalentLevel = dto.talentLevel.Value;
		}
		await _db.Updateable<CharInfoDao>(charInfoDao).Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.InvenIndex == dto.invenIndex)).ExecuteCommandAsync();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "msg", "ok" }
		};
	}

	public async Task<Dictionary<string, object>> AdminSendMail(AdminSendMailDto dto)
	{
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().SingleAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.UserId == dto.uid));
		if (userInfoDao == null)
		{
			return new Dictionary<string, object>
			{
				{ "code", 400 },
				{ "msg", "Usuario no encontrado" }
			};
		}
		MailInfoDao mailInfoDao = new MailInfoDao
		{
			Uid = userInfoDao.OwnerIndex,
			Type = 2,
			MailId = 1,
			SenderText = "Admin",
			TitleText = (dto.title ?? "Correo del GM"),
			MessageText = "",
			RewardExpireTime = 1882926205000L,
			ItemType = dto.type,
			ItemId = dto.itemId,
			ItemCount = dto.count,
			IsOpen = 0,
			OpenTime = 0L,
			CreateTime = TimestampUtil.GetCurrentTimestamp(),
			HistoryDeleteTime = 0L,
			IsCash = 0
		};
		await _db.Insertable<MailInfoDao>(mailInfoDao).ExecuteCommandAsync();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "msg", "ok" }
		};
	}

	public async Task<Dictionary<string, object>> GetServerStats()
	{
		int playerCount = await _db.Queryable<UserInfoDao>().CountAsync();
		int charCount = await _db.Queryable<CharInfoDao>().CountAsync();
		int equipCount = await _db.Queryable<EquipInfoDao>().CountAsync();
		int itemCount = await _db.Queryable<ItemInfoDao>().CountAsync();
		int mailCount = await _db.Queryable<MailInfoDao>().CountAsync();
		int accountCount = await _db.Queryable<AccountDao>().CountAsync();
		DateTime dateTime = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, 0, 0, 0, DateTimeKind.Local);
		long todayStartTs = new DateTimeOffset(dateTime).ToUnixTimeMilliseconds();
		int num = await _db.Queryable<UserInfoDao>().Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.LoginDate >= todayStartTs)).CountAsync();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "playerCount", playerCount },
			{ "charCount", charCount },
			{ "equipCount", equipCount },
			{ "itemCount", itemCount },
			{ "mailCount", mailCount },
			{ "accountCount", accountCount },
			{ "todayPlayers", num }
		};
	}

	public async Task<Dictionary<string, object>> DeletePlayer(long ownerIndex)
	{
		if (await _db.Queryable<UserInfoDao>().Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == ownerIndex)).FirstAsync() == null)
		{
			return new Dictionary<string, object>
			{
				{ "code", 404 },
				{ "msg", "Jugador no encontrado" }
			};
		}
		await _db.Deleteable<UserInfoDao>().Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == ownerIndex)).ExecuteCommandAsync();
		await _db.Deleteable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == ownerIndex)).ExecuteCommandAsync();
		await _db.Deleteable<EquipInfoDao>().Where((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao x) => x.Uid == ownerIndex)).ExecuteCommandAsync();
		await _db.Deleteable<ItemInfoDao>().Where((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == ownerIndex)).ExecuteCommandAsync();
		await _db.Deleteable<DeckInfoDao>().Where((Expression<Func<DeckInfoDao, bool>>)((DeckInfoDao x) => x.Uid == ownerIndex)).ExecuteCommandAsync();
		await _db.Deleteable<MailInfoDao>().Where((Expression<Func<MailInfoDao, bool>>)((MailInfoDao x) => x.Uid == ownerIndex)).ExecuteCommandAsync();
		return new Dictionary<string, object>
		{
			{ "code", 200 },
			{ "msg", "ok" }
		};
	}

	private static string BuildAdminToken(string uid, string userName, int role)
	{
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Expected Obj, but got Unknown
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Expected Obj, but got Unknown
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Expected Obj, but got Unknown
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		List<Claim> list = new List<Claim>
		{
			new Claim("user", uid),
			new Claim("userName", userName),
			new Claim("role", role.ToString())
		};
		DateTime value = DateTime.Now.AddSeconds(86400.0);
		byte[] bytes = Encoding.UTF8.GetBytes("1bece8b1c0cfa6ed404d0473d920f2a8");
		SymmetricSecurityKey val = new SymmetricSecurityKey(bytes);
		SigningCredentials val2 = new SigningCredentials((SecurityKey)(object)val, "HS256");
		JwtSecurityToken val3 = new JwtSecurityToken("blue", "blue", (IEnumerable<Claim>)list, (DateTime?)null, (DateTime?)value, val2);
		return ((SecurityTokenHandler)new JwtSecurityTokenHandler()).WriteToken((SecurityToken)(object)val3);
	}
}
