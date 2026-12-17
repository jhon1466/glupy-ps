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
db.CodeFirst.InitTables(new[]{"EvilCastleRogueLikeRunDao","EvilCastleRogueLikeInfoDao","EvilCastleInfoDao","EvilCastleTowerInfoDao","EvilCastleDailyRewardStateDao","ItemInfoDao","UserInfoDao"}.Select(n=>asm.GetType("Bd2.Server.DAO.Game."+n)!).ToArray());
string N(string n)=> "Bd2.Server.Common.Proto.Net."+n;
IMessage Msg(string n, Action<IMessage> set){ var m=(IMessage)Activator.CreateInstance(asm.GetType(N(n))!)!; set(m); return m; }
void SetP(object o,string p,object v)=>o.GetType().GetProperty(p)!.SetValue(o,v);
object GetP(object o,string p)=>o.GetType().GetProperty(p)!.GetValue(o)!;
var aes = asm.GetType("Bd2.Server.Common.Utils.AesUtils")!;
var svcT = asm.GetType("Bd2.Server.Services.Game.GameEvilCastleService")!;

var svc = Activator.CreateInstance(svcT, db)!; var actT = asm.GetType("Bd2.Server.Services.Game.GameEvilCastleInfoService")!; var act = Activator.CreateInstance(actT, null, db, null)!;
IMessage Call(string ep, IMessage req, string resp){
  var tgt = svcT.GetMethod(ep)!=null ? svc : act; var r = tgt.GetType().GetMethod(ep)!.Invoke(tgt, new object[]{ Convert.ToBase64String(req.ToByteArray()), "2" })!;
  int err=(int)(r.GetType().GetProperty("errorType")?.GetValue(r) ?? r.GetType().GetField("errorType")!.GetValue(r))!; 
  if(err!=0){ Console.WriteLine($"  {ep}: ERROR {err}"); return null!; }
  var data=(string)(r.GetType().GetProperty("data")?.GetValue(r) ?? r.GetType().GetField("data")!.GetValue(r))!;
  var raw=Convert.FromBase64String((string)aes.GetMethod("AesDecrypt")!.Invoke(null,new object[]{data})!);
  var d=(Google.Protobuf.Reflection.MessageDescriptor)asm.GetType(N(resp))!.GetProperty("Descriptor")!.GetValue(null)!;
  var m=d.Parser.ParseFrom(raw); var js=new JsonFormatter(JsonFormatter.Settings.Default).Format(m); Console.WriteLine($"  {ep}: OK {(js.Length>230?js.Substring(0,230)+"...":js)}"); return m;
}
IMessage Cl(IMessage m){ var d=m.Descriptor; return d.Parser.ParseFrom(m.ToByteArray()); }
var ops = asm.GetType("Bd2.Server.Common.Managers.InventoryOps")!;
long Bal(int t,int id)=>(long)ops.GetMethod("GetBalance")!.Invoke(null,new object[]{db,2L,t,id})!;
System.Collections.IList L(IMessage m,string p)=>(System.Collections.IList)GetP(m,p);
IMessage R(string n, Action<IMessage>? f=null)=>Msg(n+"Request", m=>f?.Invoke(m));
var infoT=asm.GetType(N("EvilCastleRogueLikeInfoResponse"))!;
IMessage Run(){ var st=db.Ado.GetString("select State from EvilCastleRogueLikeRun where Uid=2"); if(string.IsNullOrEmpty(st)) return null!; var d=(Google.Protobuf.Reflection.MessageDescriptor)infoT.GetProperty("Descriptor")!.GetValue(null)!; return d.Parser.ParseFrom(Convert.FromBase64String(st)); }
void SaveRunState(IMessage m)=>db.Ado.ExecuteCommand("update EvilCastleRogueLikeRun set State=@s where Uid=2", new{s=Convert.ToBase64String(m.ToByteArray())});
int State(){ var r=Run(); return r==null?-1:(int)GetP(GetP(r,"StateInfo"),"State"); }
IMessage Battle(int result, bool fullHp=true){
  var run=Run(); var req=(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndRequest"))!)!; SetP(req,"BattleResult",result); SetP(req,"TotalDamage",123456789L);
  foreach(var c in L(run,"CharInfo")){ var cc=Cl((IMessage)c); if(!fullHp) SetP(cc,"Hp",(long)GetP(cc,"Hp")/2); L(req,"CharInfo").Add(cc);} 
  var resp=(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndResponse"))!)!;
  svcT.GetMethod("OnRogueLikeBattleEnd")!.Invoke(svc,new object[]{2L,req,resp}); return resp; }
db.Ado.ExecuteCommand("delete from EvilCastleRogueLikeRun; delete from EvilCastleRogueLikeInfo; delete from EvilCastleInfo; delete from EvilCastleTowerInfo; delete from EvilCastleDailyRewardState; update UserInfo set RogueLikeAp=3 where OwnerIndex=2");

Console.WriteLine("1) Roguelike: info, nivel 2 bloqueado, entrar nivel 1:");
Call("EvilCastleRogueLikeInfo", R("EvilCastleRogueLikeInfo"), "EvilCastleRogueLikeInfoResponse");
Call("EvilCastleRogueLikeEnter", R("EvilCastleRogueLikeEnter",m=>SetP(m,"Level",2)), "EvilCastleRogueLikeEnterResponse");
var en=Call("EvilCastleRogueLikeEnter", R("EvilCastleRogueLikeEnter",m=>SetP(m,"Level",1)), "EvilCastleRogueLikeEnterResponse");
Console.WriteLine($"   AP tras entrar: {db.Ado.GetInt("select RogueLikeAp from UserInfo where OwnerIndex=2")} (3-1=2); pisos: {L(en,"FloorInfo").Count}");
Call("EvilCastleRogueLikeEnter", R("EvilCastleRogueLikeEnter",m=>SetP(m,"Level",1)), "EvilCastleRogueLikeEnterResponse");

Console.WriteLine("2) Elegir 5 trajes iniciales (1 reroll, el 2º falla), id fuera de la lista falla:");
Call("EvilCastleRogueLikeRewardReRoll", R("EvilCastleRogueLikeRewardReRoll"), "EvilCastleRogueLikeRewardReRollResponse");
Call("EvilCastleRogueLikeRewardReRoll", R("EvilCastleRogueLikeRewardReRoll"), "EvilCastleRogueLikeRewardReRollResponse");
Call("EvilCastleRogueLikeSelectReward", R("EvilCastleRogueLikeSelectReward",m=>{SetP(m,"Type",1);SetP(m,"Id",999999);}), "EvilCastleRogueLikeSelectRewardResponse");
for(int i=0;i<5;i++){ var ch=GetP(Run(),"ChoiceInfo"); int id=(int)L((IMessage)ch,"Id")[0]; Call("EvilCastleRogueLikeSelectReward", R("EvilCastleRogueLikeSelectReward",m=>{SetP(m,"Type",1);SetP(m,"Id",id);}), "EvilCastleRogueLikeSelectRewardResponse"); }
var run0=Run(); Console.WriteLine($"   personajes {L(run0,"CharInfo").Count}, mazo {L(run0,"DeckInfo").Count}, estado {State()} (0 = mapa), oro {GetP(run0,"RogueLikeGold")}");
Console.WriteLine("   " + string.Join(", ", L(run0,"CharInfo").Cast<IMessage>().Select(c=>$"char {GetP(c,"Id")} hp {GetP(c,"Hp")}")));

Console.WriteLine("3) Mejoras de traje, ráfaga, guardar mazo, cambio de miembro, revivir:");
long cidx=(long)GetP((IMessage)L(run0,"CostumeInfo")[0],"InvenIndex");
Call("EvilCastleRogueLikeCostumeUpgrade", R("EvilCastleRogueLikeCostumeUpgrade",m=>{SetP(m,"InvenIndex",cidx);SetP(m,"UpgradeCount",2);}), "EvilCastleRogueLikeCostumeUpgradeResponse");
Call("EvilCastleRogueLikeCostumeUpgrade", R("EvilCastleRogueLikeCostumeUpgrade",m=>{SetP(m,"InvenIndex",cidx);SetP(m,"UpgradeCount",9);}), "EvilCastleRogueLikeCostumeUpgradeResponse");
Call("EvilCastleRogueLikeCostumeBurstUpgrade", R("EvilCastleRogueLikeCostumeBurstUpgrade",m=>{SetP(m,"InvenIndex",cidx);SetP(m,"UpgradeCount",1);}), "EvilCastleRogueLikeCostumeBurstUpgradeResponse");
var deck=L(Run(),"DeckInfo").Cast<IMessage>().Select(d=>Cl(d)).ToList(); deck.RemoveAt(4);
Call("EvilCastleRogueLikeDeckSave", R("EvilCastleRogueLikeDeckSave",m=>{foreach(var d in deck) L(m,"DeckInfo").Add(d);}), "EvilCastleRogueLikeDeckSaveResponse");
var r1=Run(); long outIdx=(long)GetP((IMessage)L(r1,"DeckInfo")[0],"CharInvenIndex"); long inIdx=L(r1,"CharInfo").Cast<IMessage>().Select(c=>(long)GetP(c,"InvenIndex")).First(i=>L(r1,"DeckInfo").Cast<IMessage>().All(d=>(long)GetP(d,"CharInvenIndex")!=i));
Call("EvilCastleRogueLikeBattleCharChange", R("EvilCastleRogueLikeBattleCharChange",m=>{SetP(m,"DeckInCharIndex",inIdx);SetP(m,"DeckOutCharIndex",outIdx);}), "EvilCastleRogueLikeBattleCharChangeResponse");
Call("EvilCastleRogueLikeCharRevival", R("EvilCastleRogueLikeCharRevival"), "EvilCastleRogueLikeCharRevivalResponse");
var r2=Run(); SetP((IMessage)L(r2,"CharInfo")[4],"Hp",0L); SaveRunState(r2);
Call("EvilCastleRogueLikeCharRevival", R("EvilCastleRogueLikeCharRevival"), "EvilCastleRogueLikeCharRevivalResponse");

Console.WriteLine("4) Fusión de reliquias (77 + 76 -> 901):");
var r3=Run(); var relT=asm.GetType(N("RelicDBInfo"))!; foreach(var (ix,id) in new[]{(9001L,77),(9002L,76)}){ var rr=(IMessage)Activator.CreateInstance(relT)!; SetP(rr,"InvenIndex",ix); SetP(rr,"Id",id); L(r3,"RelicInfo").Add(rr);} SaveRunState(r3);
Call("EvilCastleRogueLikeRelicMix", R("EvilCastleRogueLikeRelicMix",m=>{L(m,"InvenIndex").Add(9001L);L(m,"InvenIndex").Add(9002L);}), "EvilCastleRogueLikeRelicMixResponse");
Call("EvilCastleRogueLikeRelicMix", R("EvilCastleRogueLikeRelicMix",m=>{L(m,"InvenIndex").Add(9001L);L(m,"InvenIndex").Add(9002L);}), "EvilCastleRogueLikeRelicMixResponse");

Console.WriteLine("5) Recorrer los 10 pisos (sala 1 de cada piso):");
Call("EvilCastleRogueLikeMoveFloor", R("EvilCastleRogueLikeMoveFloor",m=>{SetP(m,"Floor",3);SetP(m,"Number",1);}), "EvilCastleRogueLikeMoveFloorResponse");
var types=new Dictionary<int,int>();
IMessage final=null!;
for(int f=1; f<=10 && Run()!=null; f++){
  var rr=Run(); var fl=(IMessage)L(rr,"FloorInfo").Cast<IMessage>().First(x=>(int)GetP(x,"Number")==f); int num=(int)GetP((IMessage)L(fl,"RoomInfo")[0],"Number");
  var e=Call("EvilCastleRogueLikeRoomEnter", R("EvilCastleRogueLikeRoomEnter",m=>SetP(m,"RoomNumber",num)), "EvilCastleRogueLikeRoomEnterResponse");
  for(int guard=0; guard<6 && Run()!=null; guard++){
    int st=State(); types[st]=types.GetValueOrDefault(st)+1;
    if(st==0) break;
    if(st==3){ var br=Battle(1, f%2==0); var sc=GetP(br,"EvilCastleRogueLikeScoreInfo"); Console.WriteLine($"   piso {f}: combate ganado -> oro {GetP(br,"RogueLikeGold")} estado {GetP(GetP(br,"EvileCastleRogueLikeStateInfo"),"State")}"); if(sc!=null && (int)GetP(sc,"TotalScore")>0){ final=(IMessage)sc; } continue; }
    if(st==1||st==2){ var chI=(IMessage)GetP(Run(),"ChoiceInfo"); int id=(int)L(chI,"Id")[0]; int ty=(int)GetP(chI,"Type"); Call("EvilCastleRogueLikeSelectReward", R("EvilCastleRogueLikeSelectReward",m=>{SetP(m,"Type",ty);SetP(m,"Id",id);}), "EvilCastleRogueLikeSelectRewardResponse"); continue; }
    if(st==5){ Call("EvilCastleRogueLikeEventSelect", R("EvilCastleRogueLikeEventSelect",m=>SetP(m,"ChoiceId",1)), "EvilCastleRogueLikeEventSelectResponse"); continue; }
    if(st==6||st==7){ long rid=(long)GetP((IMessage)L(Run(),"RelicInfo")[0],"InvenIndex"); Call("EvilCastleRogueLikeEventChoice", R("EvilCastleRogueLikeEventChoice",m=>{SetP(m,"Id",(int)rid);}), "EvilCastleRogueLikeEventChoiceResponse"); continue; }
    if(st==4){ var shop=(IMessage)GetP(Run(),"ShopInfo"); Console.WriteLine($"   tienda: {L(shop,"ItemInfo").Count} artículos, reroll {GetP(shop,"ReRollPrice")}"); Call("EvilCastleRogueLikeShopReRoll", R("EvilCastleRogueLikeShopReRoll"), "EvilCastleRogueLikeShopReRollResponse"); var it=(IMessage)L((IMessage)GetP(Run(),"ShopInfo"),"ItemInfo").Cast<IMessage>().First(x=>(int)GetP(x,"Type")==3); Call("EvilCastleRogueLikeShopBuy", R("EvilCastleRogueLikeShopBuy",m=>{SetP(m,"Type",3);SetP(m,"Id",0);}), "EvilCastleRogueLikeShopBuyResponse"); Call("EvilCastleRogueLikeShopBuy", R("EvilCastleRogueLikeShopBuy",m=>{SetP(m,"Type",3);SetP(m,"Id",0);}), "EvilCastleRogueLikeShopBuyResponse"); Call("EvilCastleRogueLikeShopExit", R("EvilCastleRogueLikeShopExit"), "EvilCastleRogueLikeShopExitResponse"); continue; }
    Console.WriteLine($"   estado inesperado {st}"); break;
  }
}
Console.WriteLine($"   estados vistos: {string.Join(", ", types.Select(k=>$"{k.Key}x{k.Value}"))}; partida activa: {Run()!=null}");
if(final!=null) Console.WriteLine("   puntuación final: "+new JsonFormatter(JsonFormatter.Settings.Default).Format(final));
var prof=db.Ado.SqlQuery<dynamic>("select Obsidian,MaxTryLevel,MaxRewardLevel,BestScore,TotalScore from EvilCastleRogueLikeInfo where Uid=2")[0];
Console.WriteLine($"   perfil: obsidiana {prof.Obsidian}, nivel máx {prof.MaxTryLevel}, recompensa nivel {prof.MaxRewardLevel}, mejor {prof.BestScore}; item 603 = {Bal(8,603)}");

Console.WriteLine("6) Crecimiento, batalla rápida, ranking, temporada:");
Call("EvilCastleRogueLikeGrowth", R("EvilCastleRogueLikeGrowth",m=>{var g=(IMessage)Activator.CreateInstance(asm.GetType(N("EvilCastleRogueLikeGrowthDBInfo"))!)!; SetP(g,"Type",1); SetP(g,"Level",2); SetP(m,"GrowthInfo",g);}), "EvilCastleRogueLikeGrowthResponse");
Call("EvilCastleRogueLikeGrowth", R("EvilCastleRogueLikeGrowth",m=>{var g=(IMessage)Activator.CreateInstance(asm.GetType(N("EvilCastleRogueLikeGrowthDBInfo"))!)!; SetP(g,"Type",1); SetP(g,"Level",1); SetP(m,"GrowthInfo",g);}), "EvilCastleRogueLikeGrowthResponse");
Call("EvilCastleRogueLikeQuickBattle", R("EvilCastleRogueLikeQuickBattle",m=>{SetP(m,"Level",2);SetP(m,"ClearCount",1);}), "EvilCastleRogueLikeQuickBattleResponse");
Call("EvilCastleRogueLikeQuickBattle", R("EvilCastleRogueLikeQuickBattle",m=>{SetP(m,"Level",1);SetP(m,"ClearCount",1);}), "EvilCastleRogueLikeQuickBattleResponse");
Call("EvilCastleRogueLikeRankInfo", R("EvilCastleRogueLikeRankInfo"), "EvilCastleRogueLikeRankInfoResponse");
Call("EvilCastleRogueLikeAllUserScoreInfo", R("EvilCastleRogueLikeAllUserScoreInfo"), "EvilCastleRogueLikeAllUserScoreInfoResponse");
Call("EvilCastleRogueLikeSeasonReward", R("EvilCastleRogueLikeSeasonReward"), "EvilCastleRogueLikeSeasonRewardResponse");
Call("EvilCastleRogueLikeInfo", R("EvilCastleRogueLikeInfo"), "EvilCastleRogueLikeInfoResponse");

Console.WriteLine("7) Nueva partida (AP restante) y derrota / abandono:");
Call("EvilCastleRogueLikeEnter", R("EvilCastleRogueLikeEnter",m=>SetP(m,"Level",2)), "EvilCastleRogueLikeEnterResponse");
for(int i=0;i<5;i++){ var ch=GetP(Run(),"ChoiceInfo"); int id=(int)L((IMessage)ch,"Id")[0]; svcT.GetMethod("EvilCastleRogueLikeSelectReward")!.Invoke(svc,new object[]{Convert.ToBase64String(R("EvilCastleRogueLikeSelectReward",m=>{SetP(m,"Type",1);SetP(m,"Id",id);}).ToByteArray()),"2"}); }
Call("EvilCastleRogueLikeGiveUpInfo", R("EvilCastleRogueLikeGiveUpInfo"), "EvilCastleRogueLikeGiveUpInfoResponse");
Call("EvilCastleRogueLikeRoomEnter", R("EvilCastleRogueLikeRoomEnter",m=>SetP(m,"RoomNumber",1)), "EvilCastleRogueLikeRoomEnterResponse");
var lose=Battle(2); Console.WriteLine($"   derrota -> partida activa: {Run()!=null}; puntuación {GetP(GetP(lose,"EvilCastleRogueLikeScoreInfo"),"TotalScore")}");
Call("EvilCastleRogueLikeGiveUp", R("EvilCastleRogueLikeGiveUp"), "EvilCastleRogueLikeGiveUpResponse");

Console.WriteLine("8) Castillo clásico: combate en la etapa 1, puntos, recompensa de etapa, ranking, diaria:");
var enterT=asm.GetType(N("BattleEnterRequest"))!; var enter=(IMessage)Activator.CreateInstance(enterT)!; SetP(enter,"GroupId",1); SetP(enter,"BattleMode",7);
var breq=(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndRequest"))!)!; SetP(breq,"BattleResult",1); SetP(breq,"TotalDamage",500000L);
foreach(var hp in new long[]{100,100,100,0}){ var c=(IMessage)Activator.CreateInstance(asm.GetType(N("CharDBInfo"))!)!; SetP(c,"Hp",hp); L(breq,"CharInfo").Add(c);} 
var bresp=(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndResponse"))!)!;
svcT.GetMethod("OnEvilCastleBattleEnd")!.Invoke(svc,new object[]{2L,enter,breq,bresp});
Console.WriteLine("   fin de combate: "+new JsonFormatter(JsonFormatter.Settings.Default).Format(bresp));
Call("EvilCastleInfo", R("EvilCastleInfo"), "EvilCastleInfoResponse");
Call("EvilCastlePing", R("EvilCastlePing",m=>SetP(m,"StageIndex",1)), "EvilCastlePingResponse");
long coin0=Bal(18,0);
Call("EvilCastleStageClearReward", R("EvilCastleStageClearReward",m=>SetP(m,"StageIndex",1)), "EvilCastleStageClearRewardResponse");
Call("EvilCastleStageClearReward", R("EvilCastleStageClearReward",m=>SetP(m,"StageIndex",1)), "EvilCastleStageClearRewardResponse");
Call("EvilCastleStageClearReward", R("EvilCastleStageClearReward",m=>SetP(m,"StageIndex",2)), "EvilCastleStageClearRewardResponse");
Console.WriteLine($"   moneda Evil Castle +{Bal(18,0)-coin0}");
Call("EvilCastleRankingInfo", R("EvilCastleRankingInfo",m=>SetP(m,"StageIndex",1)), "EvilCastleRankingInfoResponse");
Call("EvilCastleStageRankingInfo", R("EvilCastleStageRankingInfo",m=>SetP(m,"StageIndex",1)), "EvilCastleStageRankingInfoResponse");
Call("EvilCastleDailyRewardState", R("EvilCastleDailyRewardState"), "EvilCastleDailyRewardStateResponse");
Call("EvilCastleDailyReward", R("EvilCastleDailyReward"), "EvilCastleDailyRewardResponse");
Call("EvilCastleDailyReward", R("EvilCastleDailyReward"), "EvilCastleDailyRewardResponse");

Console.WriteLine("9) Torre de la Codicia: piso 2 superado con retos 1 y 3:");
var ten=(IMessage)Activator.CreateInstance(enterT)!; SetP(ten,"BattleMode",16); SetP(ten,"BattleDeck",10002);
var treq=(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndRequest"))!)!; SetP(treq,"BattleResult",1); L(treq,"AchieveIndex").Add(1); L(treq,"AchieveIndex").Add(3);
var tresp=(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndResponse"))!)!;
svcT.GetMethod("OnTowerBattleEnd")!.Invoke(svc,new object[]{2L,ten,treq,tresp});
Call("EvilCastleTowerInfo", R("EvilCastleTowerInfo"), "EvilCastleTowerInfoResponse");
Console.WriteLine("10) Etapa 2 (total >= 10000): recompensa diaria una vez al día:");
var enter2=(IMessage)Activator.CreateInstance(enterT)!; SetP(enter2,"GroupId",2); SetP(enter2,"BattleMode",7);
svcT.GetMethod("OnEvilCastleBattleEnd")!.Invoke(svc,new object[]{2L,enter2,breq,(IMessage)Activator.CreateInstance(asm.GetType(N("BattleEndResponse"))!)!});
Call("EvilCastleDailyRewardState", R("EvilCastleDailyRewardState"), "EvilCastleDailyRewardStateResponse");
Call("EvilCastleDailyReward", R("EvilCastleDailyReward"), "EvilCastleDailyRewardResponse");
Call("EvilCastleDailyReward", R("EvilCastleDailyReward"), "EvilCastleDailyRewardResponse");
Call("EvilCastleRankingInfo", R("EvilCastleRankingInfo"), "EvilCastleRankingInfoResponse");
