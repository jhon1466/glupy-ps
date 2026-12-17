#:property TargetFramework=net8.0
#:property PublishAot=false
#:package SqlSugarCore@5.1.4.*
#:package Google.Protobuf@3.28.2
#:package Newtonsoft.Json@13.*
#:package Microsoft.Extensions.Logging.Abstractions@8.*
using System.Reflection;
using SqlSugar;
using Google.Protobuf;
using Microsoft.Extensions.Logging.Abstractions;
var asm = Assembly.LoadFrom("E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0/GlupyPS.Server.dll");
AppDomain.CurrentDomain.AssemblyResolve += (s,e)=>{ var p=Path.Combine("E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0", new AssemblyName(e.Name).Name+".dll"); return File.Exists(p)?Assembly.LoadFrom(p):null; };
asm.GetType("Bd2.Server.Common.DB.DesignDbHelper")!.GetProperty("DesignDbDirectory")!.SetValue(null, "E:/Documentos/glupy-ps/server/design_dbs");
var db = new SqlSugarClient(new ConnectionConfig{ ConnectionString="Data Source=C:/Users/jhon/AppData/Local/Temp/claude/s/545588898627/scratchpad/gtest/game_copy.db", DbType=DbType.Sqlite, IsAutoCloseConnection=true, InitKeyType=InitKeyType.Attribute });
// crear tablas nuevas como hace el servidor al arrancar
db.CodeFirst.InitTables(new[]{"MiniGameRecordDao","ItemInfoDao","CostumeInfoDao","MiniGameDefenseInfoDao","EventScheduleConfigDao"}.Select(n=>asm.GetType("Bd2.Server.DAO.Game."+n)!).ToArray());
string N(string n)=> "Bd2.Server.Common.Proto.Net."+n;
IMessage Msg(string n, Action<IMessage> set){ var m=(IMessage)Activator.CreateInstance(asm.GetType(N(n))!)!; set(m); return m; }
void SetP(object o,string p,object v)=>o.GetType().GetProperty(p)!.SetValue(o,v);
object GetP(object o,string p)=>o.GetType().GetProperty(p)!.GetValue(o)!;
var aes = asm.GetType("Bd2.Server.Common.Utils.AesUtils")!;
var svcT = asm.GetType("Bd2.Server.Services.Game.GameMiniGameService")!;

var svc = Activator.CreateInstance(svcT, db)!; var actT = asm.GetType("Bd2.Server.Services.Game.GameMiniGameService")!; var act = Activator.CreateInstance(actT, db)!;
IMessage Call(string ep, IMessage req, string resp){
  var tgt = svcT.GetMethod(ep)!=null ? svc : act; var r = tgt.GetType().GetMethod(ep)!.Invoke(tgt, new object[]{ Convert.ToBase64String(req.ToByteArray()), "2" })!;
  int err=(int)(r.GetType().GetProperty("errorType")?.GetValue(r) ?? r.GetType().GetField("errorType")!.GetValue(r))!; 
  if(err!=0){ Console.WriteLine($"  {ep}: ERROR {err}"); return null!; }
  var data=(string)(r.GetType().GetProperty("data")?.GetValue(r) ?? r.GetType().GetField("data")!.GetValue(r))!;
  var raw=Convert.FromBase64String((string)aes.GetMethod("AesDecrypt")!.Invoke(null,new object[]{data})!);
  var d=(Google.Protobuf.Reflection.MessageDescriptor)asm.GetType(N(resp))!.GetProperty("Descriptor")!.GetValue(null)!;
  var m=d.Parser.ParseFrom(raw); var js=new JsonFormatter(JsonFormatter.Settings.Default).Format(m); Console.WriteLine($"  {ep}: OK {(js.Length>230?js.Substring(0,230)+"...":js)}"); return m;
}


var ops = asm.GetType("Bd2.Server.Common.Managers.InventoryOps")!;
long Bal(int t,int id)=>(long)ops.GetMethod("GetBalance")!.Invoke(null,new object[]{db,2L,t,id})!;
void Give(int t,int id,int n)=>ops.GetMethod("Grant")!.Invoke(null,new object[]{db,2L,t,id,n});
System.Collections.IList L(IMessage m,string p)=>(System.Collections.IList)GetP(m,p);
IMessage R(string n, Action<IMessage>? f=null)=>Msg(n+"Request", m=>f?.Invoke(m));
long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
db.Ado.ExecuteCommand($"delete from EventScheduleConfig where Id>=9001; insert into EventScheduleConfig(Id,EventType,EventId,EventSubId,StartDate,EndDate) values (9001,13,1,0,{now-1000},{now+86400000}),(9002,12,1,0,{now-1000},{now+86400000}),(9003,19,1,0,{now-1000},{now+86400000}),(9004,11,1,0,{now-1000},{now+86400000})");

Console.WriteLine("1) Bingo (10 fichas 2006 por jugada): sin fichas, luego 25 jugadas hasta completar:");
Call("MiniGameBingoInfo", R("MiniGameBingoInfo",m=>L(m,"EventScheduleId").Add(9001)), "MiniGameBingoInfoResponse");
Call("MiniGameBingoPlay", R("MiniGameBingoPlay",m=>{SetP(m,"EventScheduleId",9001);SetP(m,"PlayCount",1);}), "MiniGameBingoPlayResponse");
Give(8,2006,250); long g0=Bal(4,0);
IMessage last=null!; for(int i=0;i<25;i++){ last=svcT.GetMethod("MiniGameBingoPlay")!.Invoke(svc,new object[]{Convert.ToBase64String(R("MiniGameBingoPlay",m=>{SetP(m,"EventScheduleId",9001);SetP(m,"PlayCount",1);}).ToByteArray()),"2"}) as IMessage ?? last; }
Call("MiniGameBingoPlay", R("MiniGameBingoPlay",m=>{SetP(m,"EventScheduleId",9001);SetP(m,"PlayCount",1);}), "MiniGameBingoPlayResponse");
Console.WriteLine($"   fichas: {Bal(8,2006)} (250-260 => la 26ª falla, quedan 0) oro ganado: {Bal(4,0)-g0}");
Call("MiniGameBingoInfo", R("MiniGameBingoInfo",m=>L(m,"EventScheduleId").Add(9001)), "MiniGameBingoInfoResponse");

Console.WriteLine("2) Tablero (dado, 10 fichas 2005): sin y con fichas x3:");
Call("MiniGameBoardPlay", R("MiniGameBoardPlay",m=>SetP(m,"EventScheduleId",9002)), "MiniGameBoardPlayResponse");
Give(8,2005,30);
for(int i=0;i<3;i++) Call("MiniGameBoardPlay", R("MiniGameBoardPlay",m=>SetP(m,"EventScheduleId",9002)), "MiniGameBoardPlayResponse");
Call("MiniGameBoardInfo", R("MiniGameBoardInfo",m=>L(m,"EventScheduleId").Add(9002)), "MiniGameBoardInfoResponse");

Console.WriteLine("3) Ruleta: gratis 1/día, segunda gratis falla, 10 tiradas pagadas (ficha 2039):");
Call("MiniGameRouletteInfo", R("MiniGameRouletteInfo",m=>L(m,"EventScheduleId").Add(9003)), "MiniGameRouletteInfoResponse");
var free=asm.GetType(N("Define_MiniGameRouletteDrawType"))!; 
Call("MiniGameRouletteDraw", R("MiniGameRouletteDraw",m=>{SetP(m,"EventScheduleId",9003);SetP(m,"DrawType",Enum.ToObject(free,0));}), "MiniGameRouletteDrawResponse");
Call("MiniGameRouletteDraw", R("MiniGameRouletteDraw",m=>{SetP(m,"EventScheduleId",9003);SetP(m,"DrawType",Enum.ToObject(free,0));}), "MiniGameRouletteDrawResponse");
Call("MiniGameRouletteDraw", R("MiniGameRouletteDraw",m=>{SetP(m,"EventScheduleId",9003);SetP(m,"DrawType",Enum.ToObject(free,1));SetP(m,"DrawCount",10);}), "MiniGameRouletteDrawResponse");
Give(8,2039,10);
Call("MiniGameRouletteDraw", R("MiniGameRouletteDraw",m=>{SetP(m,"EventScheduleId",9003);SetP(m,"DrawType",Enum.ToObject(free,1));SetP(m,"DrawCount",10);}), "MiniGameRouletteDrawResponse");
Call("MiniGameRouletteInfo", R("MiniGameRouletteInfo",m=>L(m,"EventScheduleId").Add(9003)), "MiniGameRouletteInfoResponse");

Console.WriteLine("4) Supervivencia: info, fase 2 bloqueada, fase 1, jugar, habilidades, terminar:");
var si=Call("MiniGameSurvivalInfo", R("MiniGameSurvivalInfo"), "MiniGameSurvivalInfoResponse");
int ch=(int)L(si,"ActiveCharId")[0];
Call("MiniGameSurvivalStart", R("MiniGameSurvivalStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"CharSelectId",ch);SetP(m,"MapGroupId",1);SetP(m,"MapId",2);}), "MiniGameSurvivalStartResponse");
Call("MiniGameSurvivalStart", R("MiniGameSurvivalStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"CharSelectId",ch);SetP(m,"MapGroupId",1);SetP(m,"MapId",1);}), "MiniGameSurvivalStartResponse");
Call("MiniGameSurvivalPlay", R("MiniGameSurvivalPlay",m=>{SetP(m,"IncreaseExp",300);SetP(m,"IncreaseCoin",120);}), "MiniGameSurvivalPlayResponse");
var sl=Call("MiniGameSurvivalSkillSelectList", R("MiniGameSurvivalSkillSelectList"), "MiniGameSurvivalSkillSelectListResponse");
int sk=(int)L(sl,"SkillId")[0];
Call("MiniGameSurvivalSkillUp", R("MiniGameSurvivalSkillUp",m=>SetP(m,"SkillId",sk)), "MiniGameSurvivalSkillUpResponse");
// simular 17 min de partida
var rec=db.Ado.SqlQuery<dynamic>("select Data from MiniGameRecord where Uid=2 and Game='survival:play'")[0]; string js=((string)rec.Data);
var o=Newtonsoft.Json.Linq.JObject.Parse(js); o["Start"]=(long)o["Start"]!-1020000; db.Ado.ExecuteCommand("update MiniGameRecord set Data=@d where Uid=2 and Game='survival:play'", new{d=o.ToString()});
long c0=Bal(43,0);
Call("MiniGameSurvivalEnd", R("MiniGameSurvivalEnd",m=>{SetP(m,"SurvivalTime",1000);SetP(m,"KillMonsterCount",500);}), "MiniGameSurvivalEndResponse");
Console.WriteLine($"   monedas de minijuego ganadas: {Bal(43,0)-c0} (120 + 500 por superar fase 1)");
Call("MiniGameSurvivalStart", R("MiniGameSurvivalStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"CharSelectId",ch);SetP(m,"MapGroupId",1);SetP(m,"MapId",2);}), "MiniGameSurvivalStartResponse");
Console.WriteLine("   mejoras: nivel 3 (cuesta 500+...), reset devuelve:");
Call("MiniGameSurvivalCharUpgrade", R("MiniGameSurvivalCharUpgrade",m=>{SetP(m,"UpgradeId",1);SetP(m,"TargetLevel",2);}), "MiniGameSurvivalCharUpgradeResponse");
Console.WriteLine("   monedas: "+Bal(43,0));
Call("MiniGameSurvivalCharUpgradeReset", R("MiniGameSurvivalCharUpgradeReset"), "MiniGameSurvivalCharUpgradeResetResponse");
Console.WriteLine("   monedas tras reset: "+Bal(43,0));
Call("MiniGameSurvivalInfo", R("MiniGameSurvivalInfo"), "MiniGameSurvivalInfoResponse");
Call("MiniGameSurvivalRanking", R("MiniGameSurvivalRanking"), "MiniGameSurvivalRankingResponse");

Console.WriteLine("5) Sichuan: fase 2 bloqueada, fase 1, terminar:");
Call("MiniGameSichuanStart", R("MiniGameSichuanStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"GroupId",1);SetP(m,"Id",2);}), "MiniGameSichuanStartResponse");
Call("MiniGameSichuanStart", R("MiniGameSichuanStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"GroupId",1);SetP(m,"Id",1);}), "MiniGameSichuanStartResponse");
Call("MiniGameSichuanEnd", R("MiniGameSichuanEnd",m=>SetP(m,"Score",8500)), "MiniGameSichuanEndResponse");
Call("MiniGameSichuanStart", R("MiniGameSichuanStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"GroupId",1);SetP(m,"Id",2);}), "MiniGameSichuanStartResponse");
Call("MiniGameSichuanEnd", R("MiniGameSichuanEnd",m=>SetP(m,"Score",100)), "MiniGameSichuanEndResponse");
Console.WriteLine("   grupo 2 (1 fase -> premio):");
Call("MiniGameSichuanStart", R("MiniGameSichuanStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"GroupId",2);SetP(m,"Id",1);}), "MiniGameSichuanStartResponse");
Call("MiniGameSichuanEnd", R("MiniGameSichuanEnd",m=>SetP(m,"Score",50)), "MiniGameSichuanEndResponse");
Call("MiniGameSichuanUserRecordInfo", R("MiniGameSichuanUserRecordInfo",m=>SetP(m,"EventScheduleId",9004)), "MiniGameSichuanUserRecordInfoResponse");

Console.WriteLine("6) Ritmo: canción inexistente, canción 1 normal con puntuación excesiva (se limita a 63860):");
Call("MiniGameRhythmPlayStart", R("MiniGameRhythmPlayStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"Id",999);SetP(m,"ModeType",1);}), "MiniGameRhythmPlayStartResponse");
Call("MiniGameRhythmPlayStart", R("MiniGameRhythmPlayStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"Id",1);SetP(m,"ModeType",1);}), "MiniGameRhythmPlayStartResponse");
Call("MiniGameRhythmPlayEnd", R("MiniGameRhythmPlayEnd",m=>{SetP(m,"Score",999999);SetP(m,"GradeType",1);SetP(m,"ComboType",2);}), "MiniGameRhythmPlayEndResponse");
Call("MiniGameRhythmInfo", R("MiniGameRhythmInfo",m=>SetP(m,"EventScheduleId",9004)), "MiniGameRhythmInfoResponse");

Console.WriteLine("7) PackMan: récord nuevo y no nuevo:");
Call("MiniGamePackManStart", R("MiniGamePackManStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"Mode",1);}), "MiniGamePackManStartResponse");
Call("MiniGamePackManEnd", R("MiniGamePackManEnd",m=>SetP(m,"Score",4200L)), "MiniGamePackManEndResponse");
Call("MiniGamePackManStart", R("MiniGamePackManStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"Mode",1);}), "MiniGamePackManStartResponse");
Call("MiniGamePackManEnd", R("MiniGamePackManEnd",m=>SetP(m,"Score",100L)), "MiniGamePackManEndResponse");
Call("MiniGamePackManInfo", R("MiniGamePackManInfo",m=>SetP(m,"EventScheduleId",9004)), "MiniGamePackManInfoResponse");

Console.WriteLine("8) Hopscotch: fase 1 sin superar (50%) y superada (85%):");
Call("MiniGameHopscotchGameStart", R("MiniGameHopscotchGameStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"StageId",1);}), "MiniGameHopscotchGameStartResponse");
Call("MiniGameHopscotchGameEnd", R("MiniGameHopscotchGameEnd",m=>{SetP(m,"CapturedArea",50);SetP(m,"ClearTime",100);}), "MiniGameHopscotchGameEndResponse");
Call("MiniGameHopscotchGameStart", R("MiniGameHopscotchGameStart",m=>{SetP(m,"EventScheduleId",9004);SetP(m,"StageId",1);}), "MiniGameHopscotchGameStartResponse");
Call("MiniGameHopscotchGameEnd", R("MiniGameHopscotchGameEnd",m=>{SetP(m,"CapturedArea",85);SetP(m,"ClearTime",90);}), "MiniGameHopscotchGameEndResponse");
Call("MiniGameHopscotchInfo", R("MiniGameHopscotchInfo",m=>SetP(m,"EventScheduleId",9004)), "MiniGameHopscotchInfoResponse");

Console.WriteLine("9) Carrera, acción, defensa, terminar sin empezar:");
Call("MiniGameRunEnd", R("MiniGameRunEnd",m=>SetP(m,"RecordValue",9999)), "MiniGameRunEndResponse");
Call("MiniGameRunStart", R("MiniGameRunStart",m=>SetP(m,"EventScheduleId",9004)), "MiniGameRunStartResponse");
Call("MiniGameRunEnd", R("MiniGameRunEnd",m=>SetP(m,"RecordValue",1600)), "MiniGameRunEndResponse");
Call("MiniGameRunInfo", R("MiniGameRunInfo",m=>L(m,"EventScheduleId").Add(9004)), "MiniGameRunInfoResponse");
Call("MiniGameRunQuickReward", R("MiniGameRunQuickReward",m=>SetP(m,"EventScheduleId",9004)), "MiniGameRunQuickRewardResponse");
Call("MiniGameActionStart", R("MiniGameActionStart"), "MiniGameActionStartResponse");
Call("MiniGameActionEnd", R("MiniGameActionEnd",m=>{SetP(m,"ActionMonster",5);SetP(m,"Score",777L);}), "MiniGameActionEndResponse");
Call("MiniGameActionInfo", R("MiniGameActionInfo"), "MiniGameActionInfoResponse");
Call("MiniGameFieldStart", R("MiniGameFieldStart",m=>SetP(m,"EventScheduleId",9004)), "MiniGameFieldStartResponse");
Call("MiniGameRanking", R("MiniGameRanking"), "MiniGameRankingResponse");
Call("MiniGameUserRecordInfo", R("MiniGameUserRecordInfo"), "MiniGameUserRecordInfoResponse");
