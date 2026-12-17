using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Google.Protobuf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class ActivityController : ControllerBase
{
	private readonly ISqlSugarClient _db;

	public ActivityController(ISqlSugarClient db)
	{
		_db = db;
	}

	[HttpPut]
	public GameActionResult Attendance()
	{
		AttendanceInfoResponse attendanceInfoResponse = new AttendanceInfoResponse();
		attendanceInfoResponse.AttendanceTime.Add(8L);
		attendanceInfoResponse.AttendanceTime.Add(1L);
		attendanceInfoResponse.AttendanceTime.Add(16L);
		attendanceInfoResponse.AttendanceTime.Add(1L);
		attendanceInfoResponse.AttendanceTime.Add(24L);
		attendanceInfoResponse.AttendanceTime.Add(1L);
		attendanceInfoResponse.AttendanceTime.Add(8L);
		attendanceInfoResponse.AttendanceTime.Add(463L);
		attendanceInfoResponse.AttendanceTime.Add(16L);
		attendanceInfoResponse.AttendanceTime.Add(30L);
		attendanceInfoResponse.AttendanceTime.Add(24L);
		attendanceInfoResponse.AttendanceTime.Add(1L);
		return ResultUtil.CreateResult(attendanceInfoResponse);
	}

	[HttpPut]
	public GameActionResult EventRewardHistory()
	{
		string text = "Cg0IARADGgcBAgMEBQYHCgAKAAoACgAKAAoACgAKAAoACgAKAAoACgAKAAoACgAKAAoACgwIxQMQHRoFAQIDBAUKAAoACgAKAAoACgAKAAoA";
		return new GameActionResult
		{
			packetCode = 0,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
	}

	[HttpPut]
	public GameActionResult PackEventStoryInfo()
	{
		PackEventStoryInfoResponse packEventStoryInfoResponse = new PackEventStoryInfoResponse();
		// Historias de evento ya terminadas (se guardan al terminarlas como "packevstory:evento:grupo:id").
		long uid = long.Parse(User.FindFirst("user").Value);
		string json = _db.Queryable<UserMiscStateDao>().First(x => x.Uid == uid)?.ClaimedKeysJson;
		HashSet<string> keys = new HashSet<string>();
		try { if (!string.IsNullOrWhiteSpace(json)) keys = Newtonsoft.Json.JsonConvert.DeserializeObject<HashSet<string>>(json) ?? keys; } catch { }
		foreach (string k in keys.Where(k => k.StartsWith("packevstory:")))
		{
			string[] p = k.Split(':');
			if (p.Length == 4 && int.TryParse(p[1], out int ev) && int.TryParse(p[2], out int g) && int.TryParse(p[3], out int id))
				packEventStoryInfoResponse.Info.Add(new PackEventStoryDBInfo { EventUid = ev, GroupId = g, Id = id });
		}
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)packEventStoryInfoResponse), 220);
	}

	[HttpPut]
	public GameActionResult PackEventBattleInfo()
	{
		PackEventBattleInfoResponse packEventBattleInfoResponse = new PackEventBattleInfoResponse();
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)packEventBattleInfoResponse), 220);
	}

	[HttpPut]
	public GameActionResult PackJamEvent([FromBody] string data)
	{
		PackJamEventRequest request = ProtoUtil.Deserialize<PackJamEventRequest>(data);
		PackJamEventResponse packJamEventResponse = new PackJamEventResponse();
		PackJamEventTable packJamEventTable = DesignDbHelper.LoadFromCommon<PackJamEventTable>("PackJamEventTable", PackJamEventTable.Parser).FirstOrDefault((PackJamEventTable x) => x.Id == request.PackId);
		if (packJamEventTable != null && packJamEventTable.RewardId != 0)
		{
			packJamEventResponse.PackEventReward = new ItemDBInfo
			{
				Id = packJamEventTable.RewardId,
				Type = packJamEventTable.RewardType,
				Count = packJamEventTable.RewardCount
			};
		}
		return ResultUtil.CreateResult(packJamEventResponse);
	}

}
