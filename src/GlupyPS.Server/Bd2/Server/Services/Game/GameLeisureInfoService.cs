using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using AutoMapper;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameLeisureInfoService : IGameLeisureInfoService, IBatchEndpointService
{
	private readonly ILogger<GameLeisureInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameLeisureInfoService(ILogger<GameLeisureInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CafeteriaInfoResponse cafeteriaInfoResponse = new CafeteriaInfoResponse();
		CafeteriaInfoDao cafeteriaInfoDao = _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == uidLong));
		if (cafeteriaInfoDao == null)
		{
			long num = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			cafeteriaInfoDao = new CafeteriaInfoDao
			{
				Uid = uidLong,
				Level = 1,
				RewardReceiptTime = num,
				SpawnTime = num,
				OngoingManageId = 0,
				DailyConnectionCostumeId = 0,
				CanGetPhoneNumber = 0,
				DailyNpcRewardCurrencyCount = 0,
				DailyRegularCostumeId = "[]",
				RewardedDailyRegularCostumeId = "[]"
			};
			cafeteriaInfoDao.Index = _db.Insertable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteReturnIdentity();
			_logger.LogInformation("CafeteriaInfo initialized: uid={Uid}, index={Index}", uidLong, cafeteriaInfoDao.Index);
		}
		cafeteriaInfoResponse.CafeteriaInfo = new CafeteriaDBInfo
		{
			Level = cafeteriaInfoDao.Level,
			RewardReceiptTime = cafeteriaInfoDao.RewardReceiptTime,
			SpawnTime = cafeteriaInfoDao.SpawnTime,
			OngoingManageId = cafeteriaInfoDao.OngoingManageId,
			DailyConnectionCostumeId = cafeteriaInfoDao.DailyConnectionCostumeId,
			CanGetPhoneNumber = (cafeteriaInfoDao.CanGetPhoneNumber == 1),
			DailyNpcRewardCurrencyCount = cafeteriaInfoDao.DailyNpcRewardCurrencyCount
		};
		AddDistinct(cafeteriaInfoResponse.CafeteriaInfo.DailyRegularCostumeId, ParseIds(cafeteriaInfoDao.DailyRegularCostumeId));
		AddDistinct(cafeteriaInfoResponse.CafeteriaInfo.RewardedDailyRegularCostumeId, ParseIds(cafeteriaInfoDao.RewardedDailyRegularCostumeId));
		List<CafeteriaFacilityInfoDao> list = _db.Queryable<CafeteriaFacilityInfoDao>().Where((Expression<Func<CafeteriaFacilityInfoDao, bool>>)((CafeteriaFacilityInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (CafeteriaFacilityInfoDao item in from x in list
			group x by x.FacilityId into x
			select x.First())
		{
			cafeteriaInfoResponse.FacilityInfo.Add(new CafeteriaFacilityDBInfo
			{
				FacilityId = item.FacilityId
			});
		}
		List<CafeteriaPartTimeManagerInfoDao> list2 = _db.Queryable<CafeteriaPartTimeManagerInfoDao>().Where((Expression<Func<CafeteriaPartTimeManagerInfoDao, bool>>)((CafeteriaPartTimeManagerInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (CafeteriaPartTimeManagerInfoDao item2 in from x in list2
			group x by x.PartTimeManagerId into x
			select x.First())
		{
			cafeteriaInfoResponse.PartTimeManagerInfo.Add(new CafeteriaPartTimeManagerDBInfo
			{
				PartTimeManagerId = item2.PartTimeManagerId
			});
		}
		_logger.LogInformation("CafeteriaInfo: uid={Uid}, level={Level}, facilities={Facilities}, managers={Managers}", uidLong, cafeteriaInfoDao.Level, list.Count, list2.Count);
		return ResultUtil.CreateResult(cafeteriaInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaLevelUp(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CafeteriaInfoDao cafeteriaInfoDao = _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == uidLong));
		if (cafeteriaInfoDao == null)
		{
			CafeteriaInfo(data, uid);
			cafeteriaInfoDao = _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == uidLong));
		}
		cafeteriaInfoDao.Level = Math.Max(1, cafeteriaInfoDao.Level + 1);
		_db.Updateable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteCommand();
		CafeteriaInfoResponse data2 = new CafeteriaInfoResponse
		{
			CafeteriaInfo = new CafeteriaDBInfo
			{
				Level = cafeteriaInfoDao.Level,
				RewardReceiptTime = cafeteriaInfoDao.RewardReceiptTime,
				SpawnTime = cafeteriaInfoDao.SpawnTime,
				OngoingManageId = cafeteriaInfoDao.OngoingManageId,
				DailyConnectionCostumeId = cafeteriaInfoDao.DailyConnectionCostumeId,
				CanGetPhoneNumber = (cafeteriaInfoDao.CanGetPhoneNumber == 1),
				DailyNpcRewardCurrencyCount = cafeteriaInfoDao.DailyNpcRewardCurrencyCount
			}
		};
		_logger.LogInformation("CafeteriaLevelUp: uid={Uid}, level={Level}", uidLong, cafeteriaInfoDao.Level);
		return ResultUtil.CreateResult(data2);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaManageItemAdd(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CafeteriaInfoDao cafeteriaInfoDao = _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == uidLong));
		if (cafeteriaInfoDao == null)
		{
			CafeteriaInfo(data, uid);
			cafeteriaInfoDao = _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == uidLong));
		}
		(int, int, int)? tuple = LoadNextCafeteriaManage(cafeteriaInfoDao.Level, cafeteriaInfoDao.OngoingManageId);
		if (!tuple.HasValue)
		{
			_logger.LogWarning("CafeteriaManageItemAdd: no design row for uid={Uid}, level={Level}, current={Current}", uidLong, cafeteriaInfoDao.Level, cafeteriaInfoDao.OngoingManageId);
			return ResultUtil.CreateResult(BuildCafeteriaManageItemAddResponse(cafeteriaInfoDao.OngoingManageId, 0, 0), 0);
		}
		int facilityId = tuple.Value.Item2;
		int managerId = tuple.Value.Item3;
		if (facilityId > 0 && !_db.Queryable<CafeteriaFacilityInfoDao>().Any((Expression<Func<CafeteriaFacilityInfoDao, bool>>)((CafeteriaFacilityInfoDao x) => x.Uid == uidLong && x.FacilityId == facilityId)))
		{
			_db.Insertable<CafeteriaFacilityInfoDao>(new CafeteriaFacilityInfoDao
			{
				Uid = uidLong,
				FacilityId = facilityId
			}).ExecuteCommand();
		}
		if (managerId > 0 && !_db.Queryable<CafeteriaPartTimeManagerInfoDao>().Any((Expression<Func<CafeteriaPartTimeManagerInfoDao, bool>>)((CafeteriaPartTimeManagerInfoDao x) => x.Uid == uidLong && x.PartTimeManagerId == managerId)))
		{
			_db.Insertable<CafeteriaPartTimeManagerInfoDao>(new CafeteriaPartTimeManagerInfoDao
			{
				Uid = uidLong,
				PartTimeManagerId = managerId
			}).ExecuteCommand();
		}
		cafeteriaInfoDao.OngoingManageId = tuple.Value.Item1;
		_db.Updateable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteCommand();
		_logger.LogInformation("CafeteriaManageItemAdd: uid={Uid}, level={Level}, manageId={ManageId}, facility={Facility}, manager={Manager}", uidLong, cafeteriaInfoDao.Level, tuple.Value.Item1, facilityId, managerId);
		return ResultUtil.CreateResult(BuildCafeteriaManageItemAddResponse(tuple.Value.Item1, facilityId, managerId), 0);
	}

	private static (int Id, int FacilityId, int PartTimeManagerId)? LoadNextCafeteriaManage(int level, int currentId)
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Expected Obj, but got Unknown
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Expected Obj, but got Unknown
		string commonDbPath = DesignDbHelper.GetCommonDbPath();
		if (!File.Exists(commonDbPath))
		{
			return null;
		}
		SQLiteConnection val = new SQLiteConnection("Data Source=" + commonDbPath + ";Version=3;Read Only=True;");
		try
		{
			((DbConnection)(object)val).Open();
			SQLiteCommand val2 = new SQLiteCommand("SELECT id, facilityId, parttimeId FROM [CafeteriaManageTable] WHERE groupId = @groupId AND id > @id ORDER BY id LIMIT 1", val);
			try
			{
				val2.Parameters.AddWithValue("@groupId", (object)level);
				val2.Parameters.AddWithValue("@id", (object)currentId);
				SQLiteDataReader val3 = val2.ExecuteReader();
				try
				{
					if (!((DbDataReader)(object)val3).Read())
					{
						return null;
					}
					return (Convert.ToInt32(((DbDataReader)(object)val3)["id"]), Convert.ToInt32(((DbDataReader)(object)val3)["facilityId"]), Convert.ToInt32(((DbDataReader)(object)val3)["parttimeId"]));
				}
				finally
				{
					((IDisposable)val3)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static byte[] BuildCafeteriaManageItemAddResponse(int nextManageId, int facilityId, int partTimeManagerId)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		using MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			if (nextManageId != 0)
			{
				val.WriteRawTag((byte)8);
				val.WriteInt32(nextManageId);
			}
			if (facilityId > 0)
			{
				val.WriteRawTag((byte)18);
				val.WriteMessage((IMessage)(object)new CafeteriaFacilityDBInfo
				{
					FacilityId = facilityId
				});
			}
			if (partTimeManagerId > 0)
			{
				val.WriteRawTag((byte)26);
				val.WriteMessage((IMessage)(object)new CafeteriaPartTimeManagerDBInfo
				{
					PartTimeManagerId = partTimeManagerId
				});
			}
			val.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaIntroductionStoryReward(string data, string uid)
	{
		return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 0, 0L), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaCumulativeReward(string data, string uid)
	{
		CafeteriaInfoDao cafeteriaInfoDao = EnsureCafeteria(uid);
		cafeteriaInfoDao.RewardReceiptTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		_db.Updateable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteCommand();
		return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 2, cafeteriaInfoDao.RewardReceiptTime), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaSpawnReset(string data, string uid)
	{
		return BuildSpawnResetResult(uid);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaSpawnResetCheat(string data, string uid)
	{
		return BuildSpawnResetResult(uid);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaDailyConnectionCostumeRefresh(string data, string uid)
	{
		CafeteriaInfoDao cafeteriaInfoDao = EnsureCafeteria(uid);
		cafeteriaInfoDao.DailyConnectionCostumeId = 0;
		cafeteriaInfoDao.CanGetPhoneNumber = 0;
		_db.Updateable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteCommand();
		return ResultUtil.CreateResult(BuildScalarResponse(1, 0L, 2), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRegularCostumeNoteInfo(string data, string uid)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			foreach (CafeteriaRegularCostumeNoteInfoDao costumeNote in GetCostumeNotes(uid))
			{
				val.WriteRawTag((byte)10);
				WriteMessageBytes(val, BuildNoteBytes(costumeNote.CostumeId, costumeNote.ServeCount, costumeNote.IsReceivedReward == 1));
			}
			val.Flush();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		return ResultUtil.CreateResult(memoryStream.ToArray(), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRegularCostumeNoteReward(string data, string uid)
	{
		int num = ReadProtoInt(data, 2);
		if (num <= 0)
		{
			return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 0, 0L), 0);
		}
		CafeteriaRegularCostumeNoteInfoDao cafeteriaRegularCostumeNoteInfoDao = EnsureNote(uid, num);
		cafeteriaRegularCostumeNoteInfoDao.IsReceivedReward = 1;
		_db.Updateable<CafeteriaRegularCostumeNoteInfoDao>(cafeteriaRegularCostumeNoteInfoDao).ExecuteCommand();
		return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 0, 0L), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRegularCostumeNoteAllReward(string data, string uid)
	{
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Expected Obj, but got Unknown
		List<CafeteriaRegularCostumeNoteInfoDao> costumeNotes = GetCostumeNotes(uid);
		foreach (CafeteriaRegularCostumeNoteInfoDao item in costumeNotes)
		{
			item.IsReceivedReward = 1;
		}
		if (costumeNotes.Count > 0)
		{
			_db.Updateable<CafeteriaRegularCostumeNoteInfoDao>(costumeNotes).ExecuteCommand();
		}
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			WriteEmptyReward(val, 1);
			foreach (CafeteriaRegularCostumeNoteInfoDao item2 in costumeNotes)
			{
				val.WriteRawTag((byte)16);
				val.WriteInt32(item2.CostumeId);
			}
			val.Flush();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		return ResultUtil.CreateResult(memoryStream.ToArray(), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRegularCostumeInteractionReward(string data, string uid)
	{
		int num = ReadProtoInt(data, 2);
		if (num <= 0)
		{
			return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 0, 0L), 0);
		}
		CafeteriaRegularCostumeNoteInfoDao cafeteriaRegularCostumeNoteInfoDao = EnsureNote(uid, num);
		cafeteriaRegularCostumeNoteInfoDao.ServeCount++;
		_db.Updateable<CafeteriaRegularCostumeNoteInfoDao>(cafeteriaRegularCostumeNoteInfoDao).ExecuteCommand();
		return ResultUtil.CreateResult(BuildInteractionResponse(cafeteriaRegularCostumeNoteInfoDao), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRegularCostumeInteractionAllReward(string data, string uid)
	{
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Expected Obj, but got Unknown
		List<CafeteriaRegularCostumeNoteInfoDao> costumeNotes = GetCostumeNotes(uid);
		foreach (CafeteriaRegularCostumeNoteInfoDao item in costumeNotes)
		{
			item.ServeCount++;
		}
		if (costumeNotes.Count > 0)
		{
			_db.Updateable<CafeteriaRegularCostumeNoteInfoDao>(costumeNotes).ExecuteCommand();
		}
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			WriteEmptyReward(val, 2);
			foreach (CafeteriaRegularCostumeNoteInfoDao item2 in costumeNotes)
			{
				val.WriteRawTag((byte)10);
				val.WriteInt32(item2.CostumeId);
				val.WriteRawTag((byte)26);
				WriteMessageBytes(val, BuildNoteBytes(item2.CostumeId, item2.ServeCount, item2.IsReceivedReward == 1));
			}
			val.Flush();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		return ResultUtil.CreateResult(memoryStream.ToArray(), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRewardReceiptTimeUpdateUsingCheat(string data, string uid)
	{
		CafeteriaInfoDao cafeteriaInfoDao = EnsureCafeteria(uid);
		int num = Math.Max(0, ReadProtoInt(data, 2));
		cafeteriaInfoDao.RewardReceiptTime = Math.Max(0L, cafeteriaInfoDao.RewardReceiptTime - (long)num * 60000L);
		_db.Updateable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteCommand();
		return ResultUtil.CreateResult(BuildScalarResponse(1, cafeteriaInfoDao.RewardReceiptTime), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaEventNpcInteractionReward(string data, string uid)
	{
		return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 2, 0L), 0);
	}

	[BatchEndpoint(null)]
	public GameActionResult CafeteriaRareNpcInteractionReward(string data, string uid)
	{
		return ResultUtil.CreateResult(BuildRewardResponse(1, new RewardDBInfoBundle(), 0, 0L), 0);
	}

	private GameActionResult BuildSpawnResetResult(string uid)
	{
		CafeteriaInfoDao cafeteriaInfoDao = EnsureCafeteria(uid);
		cafeteriaInfoDao.SpawnTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		cafeteriaInfoDao.DailyRegularCostumeId = "[]";
		cafeteriaInfoDao.RewardedDailyRegularCostumeId = "[]";
		cafeteriaInfoDao.DailyNpcRewardCurrencyCount = 0;
		_db.Updateable<CafeteriaInfoDao>(cafeteriaInfoDao).ExecuteCommand();
		return ResultUtil.CreateResult(BuildSpawnResponse(cafeteriaInfoDao), 0);
	}

	private CafeteriaInfoDao EnsureCafeteria(string uid)
	{
		long id = long.Parse(uid);
		CafeteriaInfoDao cafeteriaInfoDao = _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == id));
		if (cafeteriaInfoDao != null)
		{
			return cafeteriaInfoDao;
		}
		CafeteriaInfo("", uid);
		return _db.Queryable<CafeteriaInfoDao>().First((Expression<Func<CafeteriaInfoDao, bool>>)((CafeteriaInfoDao x) => x.Uid == id));
	}

	private List<CafeteriaRegularCostumeNoteInfoDao> GetCostumeNotes(string uid)
	{
		long id = long.Parse(uid);
		List<int> source = (from x in _db.Queryable<CostumeInfoDao>().Where((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.Uid == id)).ToList()
			select x.Id).Distinct().ToList();
		List<CafeteriaRegularCostumeNoteInfoDao> notes = _db.Queryable<CafeteriaRegularCostumeNoteInfoDao>().Where((Expression<Func<CafeteriaRegularCostumeNoteInfoDao, bool>>)((CafeteriaRegularCostumeNoteInfoDao x) => x.Uid == id)).ToList();
		foreach (int item in source.Where((int x) => !notes.Any((CafeteriaRegularCostumeNoteInfoDao n) => n.CostumeId == x)))
		{
			CafeteriaRegularCostumeNoteInfoDao cafeteriaRegularCostumeNoteInfoDao = new CafeteriaRegularCostumeNoteInfoDao
			{
				Uid = id,
				CostumeId = item,
				ServeCount = 0,
				IsReceivedReward = 0
			};
			cafeteriaRegularCostumeNoteInfoDao.Index = _db.Insertable<CafeteriaRegularCostumeNoteInfoDao>(cafeteriaRegularCostumeNoteInfoDao).ExecuteReturnIdentity();
			notes.Add(cafeteriaRegularCostumeNoteInfoDao);
		}
		return (from x in notes
			group x by x.CostumeId into x
			select x.First()).ToList();
	}

	private CafeteriaRegularCostumeNoteInfoDao EnsureNote(string uid, int costumeId)
	{
		long id = long.Parse(uid);
		CafeteriaRegularCostumeNoteInfoDao cafeteriaRegularCostumeNoteInfoDao = _db.Queryable<CafeteriaRegularCostumeNoteInfoDao>().First((Expression<Func<CafeteriaRegularCostumeNoteInfoDao, bool>>)((CafeteriaRegularCostumeNoteInfoDao x) => x.Uid == id && x.CostumeId == costumeId));
		if (cafeteriaRegularCostumeNoteInfoDao != null)
		{
			return cafeteriaRegularCostumeNoteInfoDao;
		}
		cafeteriaRegularCostumeNoteInfoDao = new CafeteriaRegularCostumeNoteInfoDao
		{
			Uid = id,
			CostumeId = costumeId
		};
		cafeteriaRegularCostumeNoteInfoDao.Index = _db.Insertable<CafeteriaRegularCostumeNoteInfoDao>(cafeteriaRegularCostumeNoteInfoDao).ExecuteReturnIdentity();
		return cafeteriaRegularCostumeNoteInfoDao;
	}

	private static byte[] BuildInteractionResponse(CafeteriaRegularCostumeNoteInfoDao note)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			WriteEmptyReward(val, 1);
			val.WriteRawTag((byte)18);
			WriteMessageBytes(val, BuildNoteBytes(note.CostumeId, note.ServeCount, note.IsReceivedReward == 1));
			val.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static byte[] BuildNoteBytes(int costumeId, int serveCount, bool received)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			if (costumeId != 0)
			{
				val.WriteRawTag((byte)8);
				val.WriteInt32(costumeId);
			}
			if (serveCount != 0)
			{
				val.WriteRawTag((byte)16);
				val.WriteInt32(serveCount);
			}
			if (received)
			{
				val.WriteRawTag((byte)24);
				val.WriteBool(true);
			}
			val.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static void WriteMessageBytes(CodedOutputStream output, byte[] message)
	{
		output.WriteBytes(ByteString.CopyFrom(message));
	}

	private static byte[] BuildRewardResponse(int rewardField, RewardDBInfoBundle reward, int timeField = 0, long time = 0L)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			WriteEmptyReward(val, rewardField);
			if (timeField != 0)
			{
				val.WriteRawTag((byte)(timeField * 8));
				val.WriteInt64(time);
			}
			val.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static void WriteEmptyReward(CodedOutputStream output, int field)
	{
		output.WriteRawTag((byte)(field * 8 + 2));
		output.WriteLength(0);
	}

	private static byte[] BuildScalarResponse(int field1, long value1, int field2 = 0, bool value2 = false)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			val.WriteRawTag((byte)(field1 * 8));
			val.WriteInt64(value1);
			if (field2 != 0)
			{
				val.WriteRawTag((byte)(field2 * 8));
				val.WriteBool(value2);
			}
			val.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static byte[] BuildSpawnResponse(CafeteriaInfoDao cafeteria)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		MemoryStream memoryStream = new MemoryStream();
		CodedOutputStream val = new CodedOutputStream((Stream)memoryStream);
		try
		{
			val.WriteRawTag((byte)8);
			val.WriteInt32(cafeteria.DailyConnectionCostumeId);
			val.WriteRawTag((byte)16);
			val.WriteBool(cafeteria.CanGetPhoneNumber == 1);
			val.WriteRawTag((byte)40);
			val.WriteInt32(cafeteria.DailyNpcRewardCurrencyCount);
			val.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static int ReadProtoInt(string data, int fieldNumber)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Expected Obj, but got Unknown
		try
		{
			string s = AesUtils.AesDecrypt(data);
			CodedInputStream val = new CodedInputStream(Convert.FromBase64String(s));
			try
			{
				uint num = (uint)(fieldNumber * 8);
				uint num2;
				while ((num2 = val.ReadTag()) != 0)
				{
					if (num2 == num)
					{
						return val.ReadInt32();
					}
					val.SkipLastField();
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("[Cafeteria] request parse failed: " + ex.GetType().Name + ": " + ex.Message);
		}
		return 0;
	}

	private static List<int> ParseIds(string value)
	{
		try
		{
			return string.IsNullOrWhiteSpace(value) ? new List<int>() : (JsonConvert.DeserializeObject<List<int>>(value) ?? new List<int>());
		}
		catch
		{
			return new List<int>();
		}
	}

	private static void AddDistinct(RepeatedField<int> target, IEnumerable<int> values)
	{
		foreach (int item in values.Where((int x) => x > 0).Distinct())
		{
			if (!target.Contains(item))
			{
				target.Add(item);
			}
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameHubInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MiniGameHubInfoResponse miniGameHubInfoResponse = new MiniGameHubInfoResponse();
		List<MiniGameHubInfoDao> list = _db.Queryable<MiniGameHubInfoDao>().Where((Expression<Func<MiniGameHubInfoDao, bool>>)((MiniGameHubInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (MiniGameHubInfoDao item in list)
		{
			miniGameHubInfoResponse.MiniGameHubInfo.Add(new MiniGameHubDBInfo
			{
				Slot = item.Slot,
				EventUid = item.EventUid,
				ProgressType = item.ProgressType
			});
		}
		return ResultUtil.CreateResult(miniGameHubInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult DatingInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		DatingInfoResponse datingInfoResponse = new DatingInfoResponse();
		List<DatingInfoDao> list = (from x in _db.Queryable<DatingInfoDao>().Where((Expression<Func<DatingInfoDao, bool>>)((DatingInfoDao x) => x.Uid == uidLong)).OrderByDescending((Expression<Func<DatingInfoDao, object>>)((DatingInfoDao x) => x.Index))
				.ToList()
			group x by x.GroupId into x
			select x.First()).ToList();
		foreach (DatingInfoDao item in list)
		{
			datingInfoResponse.EpisodeInfo.Add(new DatingEpisodeDBInfo
			{
				GroupId = item.GroupId,
				DatingPoint = item.DatingPoint,
				LastClearId = item.LastClearId,
				LastMessageGroupId = item.LastMessageGroupId,
				LastMessageId = item.LastMessageId,
				LastMessageUpdateTime = item.LastMessageUpdateTime
			});
		}
		var choices = _db.Queryable<DatingMessageChoiceDao>().Where(x => x.Uid == uidLong).ToList();
		foreach (var c in choices)
		{
			datingInfoResponse.MessageChoiceInfo.Add(new DatingMessageChoiceDBInfo
			{
				GroupId = c.GroupId,
				Id = c.MessageId,
				SelectTextId = c.SelectTextId
			});
			if (c.RewardClaimed)
			{
				datingInfoResponse.RewardInfo.Add(new DatingMessageRewardInfo
				{
					GroupId = c.GroupId,
					Id = c.MessageId
				});
			}
		}
		var apState = _db.Queryable<DatingApStateDao>().First(x => x.Uid == uidLong);
		if (apState != null)
		{
			DateTime n = DateTime.UtcNow;
			int today = n.Year * 10000 + n.Month * 100 + n.Day;
			datingInfoResponse.DailyPurchaseCount = apState.DayKey == today ? apState.DailyPurchaseCount : 0;
		}
		return ResultUtil.CreateResult(datingInfoResponse);
	}

	public GameActionResult LifeInfo(string data, string uid)
	{
		return new GameLifeService(_db).LifeInfo(data, uid);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CharVoteInfoResponse charVoteInfoResponse = new CharVoteInfoResponse();
		CharVoteInfoDao charVoteInfoDao = _db.Queryable<CharVoteInfoDao>().First((Expression<Func<CharVoteInfoDao, bool>>)((CharVoteInfoDao x) => x.Uid == uidLong));
		if (charVoteInfoDao != null)
		{
			charVoteInfoResponse.CurrentRound = charVoteInfoDao.CurrentRound;
			charVoteInfoResponse.NextDailyResetTime = charVoteInfoDao.NextDailyResetTime;
			charVoteInfoResponse.IsDailyReset = charVoteInfoDao.IsDailyReset == 1;
		}
		return ResultUtil.CreateResult(charVoteInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameDefenseInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MiniGameDefenseInfoResponse miniGameDefenseInfoResponse = new MiniGameDefenseInfoResponse();
		MiniGameDefenseInfoDao miniGameDefenseInfoDao = _db.Queryable<MiniGameDefenseInfoDao>().First((Expression<Func<MiniGameDefenseInfoDao, bool>>)((MiniGameDefenseInfoDao x) => x.Uid == uidLong));
		if (miniGameDefenseInfoDao != null)
		{
			miniGameDefenseInfoResponse.EventScheduleId = miniGameDefenseInfoDao.EventScheduleId;
			if (!string.IsNullOrEmpty(miniGameDefenseInfoDao.RewardInfo))
			{
				List<int> list = JsonConvert.DeserializeObject<List<int>>(miniGameDefenseInfoDao.RewardInfo);
				if (list != null)
				{
					miniGameDefenseInfoResponse.RewardInfo.Add((IEnumerable<int>)list);
				}
			}
		}
		return ResultUtil.CreateResult(miniGameDefenseInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FireWorksInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FireWorksInfoResponse fireWorksInfoResponse = new FireWorksInfoResponse();
		List<FireWorksInfoDao> list = _db.Queryable<FireWorksInfoDao>().Where((Expression<Func<FireWorksInfoDao, bool>>)((FireWorksInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (FireWorksInfoDao item in list)
		{
			fireWorksInfoResponse.RewardedGroupId.Add(item.RewardedGroupId);
		}
		return ResultUtil.CreateResult(fireWorksInfoResponse);
	}

	public GameActionResult LifeUserInfo(string data, string uid)
	{
		return new GameLifeService(_db).LifeUserInfo(data, uid);
	}
}
