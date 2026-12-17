using System;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class QuestAcceptController : ControllerBase
{
	private readonly ILogger<QuestAcceptController> _logger;

	private readonly string _dbPath;

	public QuestAcceptController(ILogger<QuestAcceptController> logger, IWebHostEnvironment env)
	{
		_logger = logger;
		_dbPath = Path.Combine(env.ContentRootPath, "game.db");
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult QuestAccept([FromBody] string data)
	{
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Expected Obj, but got Unknown
		//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b7: Expected Obj, but got Unknown
		//IL_0114: Unknown result type (might be due to invalid IL or missing references)
		//IL_011b: Expected Obj, but got Unknown
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_010a: Expected Obj, but got Unknown
		string text = User.FindFirst("user")?.Value ?? "1";
		QuestAcceptRequest questAcceptRequest = ProtoUtil.Deserialize<QuestAcceptRequest>(data);
		_logger.LogInformation("Game/QuestAccept: uid={Uid} questId={QuestId} packId={PackId} level={Level} opt={Opt}", text, questAcceptRequest.QuestId, questAcceptRequest.PackId, questAcceptRequest.QuestLevel, questAcceptRequest.QuestOpt);
		try
		{
			SQLiteConnection val = new SQLiteConnection("Data Source=" + _dbPath + ";Version=3;");
			try
			{
				((DbConnection)(object)val).Open();
				SQLiteTransaction val2 = val.BeginTransaction();
				try
				{
					SQLiteCommand val3 = new SQLiteCommand("select count(*) from QuestInfo where Uid=@u and PackId=@p", val, val2);
					val3.Parameters.AddWithValue("@u", (object)text);
					val3.Parameters.AddWithValue("@p", (object)questAcceptRequest.PackId);
					long num = Convert.ToInt64(((DbCommand)(object)val3).ExecuteScalar());
					SQLiteCommand val4 = ((num <= 0) ? new SQLiteCommand("insert into QuestInfo (Uid,PackId,QuestId,QuestClear,isPackComplete) values (@u,@p,@q,'[]',0)", val, val2) : new SQLiteCommand("update QuestInfo set QuestId=@q, isPackComplete=0 where Uid=@u and PackId=@p", val, val2));
					val4.Parameters.AddWithValue("@q", (object)questAcceptRequest.QuestId);
					val4.Parameters.AddWithValue("@p", (object)questAcceptRequest.PackId);
					val4.Parameters.AddWithValue("@u", (object)text);
					((DbCommand)(object)val4).ExecuteNonQuery();
					((DbTransaction)(object)val2).Commit();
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
		catch (Exception ex)
		{
			_logger.LogWarning("Game/QuestAccept db update failed: {Msg}", ex.Message);
		}
		QuestAcceptResponse data2 = new QuestAcceptResponse
		{
			QuestInfo = new QuestDBInfo
			{
				Id = questAcceptRequest.QuestId,
				QuestLevel = questAcceptRequest.QuestLevel,
				QuestOpt = questAcceptRequest.QuestOpt
			}
		};
		return ResultUtil.CreateResult(data2);
	}
}
