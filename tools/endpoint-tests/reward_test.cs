#:sdk Microsoft.NET.Sdk.Web
#:property TargetFramework=net8.0
#:property PublishAot=false
#:package SqlSugarCore@5.1.4.*
#:package Google.Protobuf@3.28.2
#:package Newtonsoft.Json@13.*
#:package Microsoft.Extensions.Logging.Abstractions@8.*
#:package AutoMapper@13.0.1
using System.Reflection;
using SqlSugar;
using Google.Protobuf;
using Microsoft.Extensions.Logging.Abstractions;
var asm = Assembly.LoadFrom("E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0/GlupyPS.Server.dll");
AppDomain.CurrentDomain.AssemblyResolve += (s,e)=>{ var p=Path.Combine("E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0", new AssemblyName(e.Name).Name+".dll"); return File.Exists(p)?Assembly.LoadFrom(p):null; };
asm.GetType("Bd2.Server.Common.DB.DesignDbHelper")!.GetProperty("DesignDbDirectory")!.SetValue(null, "E:/Documentos/glupy-ps/server/design_dbs");
var db = new SqlSugarClient(new ConnectionConfig{ ConnectionString="Data Source=C:/Users/jhon/AppData/Local/Temp/claude/s/545588898627/scratchpad/gtest/game_copy.db", DbType=DbType.Sqlite, IsAutoCloseConnection=true, InitKeyType=InitKeyType.Attribute });
string N(string n)=> "Bd2.Server.Common.Proto.Net."+n;
void SetP(object o,string p,object v)=>o.GetType().GetProperty(p)!.SetValue(o,v);
object GetP(object o,string p)=>o.GetType().GetProperty(p)!.GetValue(o)!;
System.Collections.IList L(object m,string p)=>(System.Collections.IList)GetP(m,p);
IMessage Msg(string n, Action<IMessage>? set=null){ var m=(IMessage)Activator.CreateInstance(asm.GetType(N(n))!)!; set?.Invoke(m); return m; }
IMessage Item(int type,int id,int count,long inv=0)=>Msg("ItemDBInfo",m=>{SetP(m,"Type",type);SetP(m,"Id",id);SetP(m,"Count",count);SetP(m,"InvenIndex",inv);});
var aes = asm.GetType("Bd2.Server.Common.Utils.AesUtils")!;
var prof=(AutoMapper.Profile)Activator.CreateInstance(asm.GetType("Bd2.Server.Config.CustomProfile")!)!;
var mapper=new AutoMapper.MapperConfiguration(c=>c.AddProfile(prof)).CreateMapper();
var ops=asm.GetType("Bd2.Server.Common.Managers.InventoryOps")!;
long Bal(int t,int id)=>(long)ops.GetMethod("GetBalance")!.Invoke(null,new object[]{db,2L,t,id})!;
string Q(string s)=>string.Join(" | ",db.Ado.SqlQuery<dynamic>(s).Select(x=>Newtonsoft.Json.JsonConvert.SerializeObject(x)));
object Make(Type t){ var c=t.GetConstructors().OrderByDescending(x=>x.GetParameters().Length).First();
  return c.Invoke(c.GetParameters().Select(p=>{ var pt=p.ParameterType; if(pt.IsAssignableFrom(db.GetType())) return (object)db; if(pt==typeof(AutoMapper.IMapper)) return mapper; if(pt.IsGenericType && pt.GetGenericTypeDefinition()==typeof(Microsoft.Extensions.Logging.ILogger<>)) return Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(pt.GetGenericArguments()));
    if(pt.IsInterface && pt.Namespace!=null && pt.Namespace.StartsWith("Bd2")){ Type[] all; try{all=asm.GetTypes();}catch(ReflectionTypeLoadException e){all=e.Types.Where(x=>x!=null).ToArray()!;} var impl=all.FirstOrDefault(x=>x.IsClass&&!x.IsAbstract&&pt.IsAssignableFrom(x)); return impl==null?null:Make(impl);} return null; }).ToArray()); }
string R(object svc,string ep,IMessage req,string resp){
  var o=svc.GetType().GetMethod(ep)!.Invoke(svc,new object[]{Convert.ToBase64String(req.ToByteArray()),"2"})!;
  int err=(int)(o.GetType().GetProperty("errorType")?.GetValue(o) ?? o.GetType().GetField("errorType")!.GetValue(o))!;
  if(err!=0) return "RECHAZADO";
  var data=(string)(o.GetType().GetProperty("data")?.GetValue(o) ?? o.GetType().GetField("data")!.GetValue(o))!;
  var d=(Google.Protobuf.Reflection.MessageDescriptor)asm.GetType(N(resp))!.GetProperty("Descriptor")!.GetValue(null)!;
  string js; try{ js=new JsonFormatter(JsonFormatter.Settings.Default).Format(d.Parser.ParseFrom(Convert.FromBase64String(data))); } catch { js=new JsonFormatter(JsonFormatter.Settings.Default).Format(d.Parser.ParseFrom(Convert.FromBase64String((string)aes.GetMethod("AesDecrypt")!.Invoke(null,new object[]{data})!))); }
  return "OK "+(js.Length>300?js.Substring(0,300)+"...":js);
}
object S(string n)=>Make(asm.GetType("Bd2.Server.Services.Game."+n)!);
var pvp=S("GamePvpService"); var shop=S("GameShopGachaService"); var misc=S("GameInventoryMiscService"); var eqx=S("GameEquipExtraService"); var wq=S("GameWorldQuestService");
Console.WriteLine("1) PvP: cobrar sin batallas, luego con 3 victorias y 1 derrota, y repetir:");
Console.WriteLine("  "+R(pvp,"PvpBattleReward",Msg("PvpBattleRewardRequest"),"PvpBattleRewardResponse"));
db.Ado.ExecuteCommand("update PvpState set WinCount=3, LoseCount=1 where Uid=2"); if(db.Ado.GetInt("select count(*) from PvpState where Uid=2")==0) Console.WriteLine("  (sin PvpState)");
long c16=Bal(16,0); Console.WriteLine("  "+R(pvp,"PvpBattleReward",Msg("PvpBattleRewardRequest"),"PvpBattleRewardResponse")+$"  moneda16 {c16}->{Bal(16,0)} (esperado +3x15 +1x8 = +53)");
Console.WriteLine("  repetir: "+R(pvp,"PvpBattleReward",Msg("PvpBattleRewardRequest"),"PvpBattleRewardResponse"));
Console.WriteLine("2) PvP temporada (rango por VP):");
Console.WriteLine("  "+R(pvp,"PvpSeasonReward",Msg("PvpSeasonRewardRequest"),"PvpSeasonRewardResponse"));
Console.WriteLine("3) Tienda: producto 182 (1500 de moneda 3, límite 5) sin y con saldo:");
db.Ado.ExecuteCommand("update UserInfo set FreeJewelry=0, Jewelry=0 where OwnerIndex=2");
IMessage Buy()=>Msg("CashShopBuyRequest",m=>{SetP(m,"GroupId",310001); L(m,"BuyInfo").Add(Msg("ProductBuyInfo",b=>{SetP(b,"ProductId",182);SetP(b,"BuyCount",1);}));});
Console.WriteLine("  sin saldo: "+R(shop,"CashShopBuy",Buy(),"CashShopBuyResponse"));
ops.GetMethod("Grant")!.Invoke(null,new object[]{db,2L,3,0,10000}); long j=Bal(3,0);
Console.WriteLine("  con saldo: "+R(shop,"CashShopBuy",Buy(),"CashShopBuyResponse")+$"  gemas {j}->{Bal(3,0)}");
Console.WriteLine("4) Bonificación 1 (pide 2 compras): "+R(shop,"CashBonusReward",Msg("CashBonusRewardRequest",m=>{SetP(m,"GroupId",1);SetP(m,"BonusId",1);}),"CashBonusRewardResponse"));
R(shop,"CashShopBuy",Buy(),"CashShopBuyResponse");
Console.WriteLine("   tras 2 compras: "+R(shop,"CashBonusReward",Msg("CashBonusRewardRequest",m=>{SetP(m,"GroupId",1);SetP(m,"BonusId",1);}),"CashBonusRewardResponse"));
Console.WriteLine("5) Recompensa de nivel 5 con experiencia 0 (rechaza): "+R(misc,"UserLevelReward",Msg("UserLevelRewardRequest",m=>L(m,"Id").Add(5)),"UserLevelRewardResponse"));
Console.WriteLine("6) Mejorar a +3 y desmontar pieza 3589:");
ops.GetMethod("Grant")!.Invoke(null,new object[]{db,2L,4,0,500000}); long g0=Bal(4,0);
Console.WriteLine("  "+R(eqx,"EquipUpgradeToBreakAuto",Msg("EquipUpgradeToBreakAutoRequest",m=>{L(m,"EquipInvenIndex").Add(3589L);SetP(m,"UpgradeTargetLevel",12);}),"EquipUpgradeToBreakAutoResponse")+$"  oro {g0}->{Bal(4,0)}; pieza: {Q("select count(*) n from EquipInfo where InvenIndex=3589")}");
Console.WriteLine("7) Historia de evento 1-1 (recompensa 200 de 2005 y 50 gemas): "+R(wq,"PackEventStoryClear",Msg("PackEventStoryClearRequest",m=>{SetP(m,"GroupId",1);SetP(m,"Id",1);}),"PackEventStoryClearResponse"));
Console.WriteLine("8) Envío 1 (grupo 124103): "+R(wq,"DispatchReward",Msg("DispatchRewardRequest",m=>L(m,"DispatchId").Add(1)),"DispatchRewardResponse"));
