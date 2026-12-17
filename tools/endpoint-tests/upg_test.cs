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
var charSvc=Activator.CreateInstance(asm.GetType("Bd2.Server.Services.Game.GameCharService")!, db, null, mapper)!;
var eqT=asm.GetType("Bd2.Server.Services.Game.GameEquipService")!;
var eqCtor=eqT.GetConstructors()[0]; var eqArgs=eqCtor.GetParameters().Select(p=>p.ParameterType.IsAssignableFrom(db.GetType())?(object)db:p.ParameterType==typeof(AutoMapper.IMapper)?mapper:null).ToArray();
var eqSvc=eqCtor.Invoke(eqArgs);
IMessage Call(object svc,string ep,IMessage req,string resp){
  var r=((dynamic)svc.GetType().GetMethod(ep)!.Invoke(svc,new object[]{req,"2"})!).Result;
  object o=r; int err=(int)(o.GetType().GetProperty("errorType")?.GetValue(o) ?? o.GetType().GetField("errorType")!.GetValue(o))!;
  if(err!=0){ Console.WriteLine($"  {ep}: RECHAZADO ({err})"); return null!; }
  var data=(string)(o.GetType().GetProperty("data")?.GetValue(o) ?? o.GetType().GetField("data")!.GetValue(o))!;
  var raw=Convert.FromBase64String((string)aes.GetMethod("AesDecrypt")!.Invoke(null,new object[]{data})!);
  var d=(Google.Protobuf.Reflection.MessageDescriptor)asm.GetType(N(resp))!.GetProperty("Descriptor")!.GetValue(null)!;
  var m=d.Parser.ParseFrom(raw); var js=new JsonFormatter(JsonFormatter.Settings.Default).Format(m); Console.WriteLine($"  {ep}: OK {(js.Length>260?js.Substring(0,260)+"...":js)}"); return m;
}
var ops=asm.GetType("Bd2.Server.Common.Managers.InventoryOps")!;
long Bal(int t,int id)=>(long)ops.GetMethod("GetBalance")!.Invoke(null,new object[]{db,2L,t,id})!;
string Q(string s)=>string.Join(" | ",db.Ado.SqlQuery<dynamic>(s).Select(x=>Newtonsoft.Json.JsonConvert.SerializeObject(x)));

Console.WriteLine("1) Subir de nivel con agua bendita (id 7 = 200 exp):");
long w7=Bal(8,7); Console.WriteLine("  antes: "+Q("select Level,Exp from CharInfo where InvenIndex=113")+$" agua7={w7}");
Call(charSvc,"CharLevelUp",Msg("CharLevelUpRequest",m=>{SetP(m,"InvenIndex",113L);L(m,"HolyWaterInfo").Add(Item(8,7,5));}),"CharLevelUpResponse");
Console.WriteLine("  después: "+Q("select Level,Exp from CharInfo where InvenIndex=113")+$" agua7={Bal(8,7)} (esperado {w7-5})");
Call(charSvc,"CharLevelUp",Msg("CharLevelUpRequest",m=>{SetP(m,"InvenIndex",113L);L(m,"HolyWaterInfo").Add(Item(8,7,999999));}),"CharLevelUpResponse");
Call(charSvc,"CharLevelUp",Msg("CharLevelUpRequest",m=>{SetP(m,"InvenIndex",999999L);L(m,"HolyWaterInfo").Add(Item(8,7,1));}),"CharLevelUpResponse");
Console.WriteLine($"2) Ascender de clase al nivel máximo (cuesta material 11 x1 + 1000 oro): oro={Bal(4,0)} mat11={Bal(8,11)}");
Call(charSvc,"CharClassUp",Msg("CharClassUpRequest",m=>SetP(m,"InvenIndex",113L)),"CharClassUpResponse");
Console.WriteLine($"  después: oro={Bal(4,0)} mat11={Bal(8,11)}");
Call(charSvc,"CharClassUp",Msg("CharClassUpRequest",m=>SetP(m,"InvenIndex",114L)),"CharClassUpResponse");

var eq=db.Ado.SqlQuery<dynamic>("select e.InvenIndex,e.Id,e.Level from EquipInfo e where e.Uid=2 and e.UseChar=0 and e.LockFlag=0 limit 3").ToList();
db.Ado.ExecuteCommand($"update EquipInfo set Level=0, SubOption='[]', Rank='[0,0,0]' where InvenIndex={eq[0].InvenIndex}");
Console.WriteLine("3) Mejorar equipo "+Newtonsoft.Json.JsonConvert.SerializeObject(eq[0])+":");
long g0=Bal(4,0); long e0=(long)eq[0].InvenIndex;
Call(eqSvc,"EquipUpgrade",Msg("EquipUpgradeRequest",m=>SetP(m,"InvenIndex",e0)),"EquipUpgradeResponse");
Console.WriteLine($"  oro {g0} -> {Bal(4,0)}; nivel ahora "+Q($"select Level from EquipInfo where InvenIndex={e0}"));
Console.WriteLine("4) Mejora en serie hasta nivel 6:");
long g1=Bal(4,0);
Call(eqSvc,"EquipSequenceUpgrade",Msg("EquipSequenceUpgradeRequest",m=>{SetP(m,"InvenIndex",e0);SetP(m,"UpgradeCount",50);SetP(m,"UpgradeTargetLevel",6);}),"EquipSequenceUpgradeResponse");
Console.WriteLine($"  oro {g1} -> {Bal(4,0)}; "+Q($"select Level,SubOption,Rank from EquipInfo where InvenIndex={e0}"));
Console.WriteLine("5) Refinar:");
long g2=Bal(4,0); long m10=Bal(8,10);
Call(eqSvc,"EquipSmelting",Msg("EquipSmeltingRequest",m=>SetP(m,"InvenIndex",e0)),"EquipSmeltingResponse");
Console.WriteLine($"  oro {g2} -> {Bal(4,0)}; mat10 {m10} -> {Bal(8,10)}");
Call(eqSvc,"EquipSequenceSmelting",Msg("EquipSequenceSmeltingRequest",m=>{SetP(m,"InvenIndex",e0);SetP(m,"SmeltingCount",5);}),"EquipSequenceSmeltingResponse");
Console.WriteLine("6) Equipar en el personaje 113 y cambiar:");
Call(eqSvc,"EquipUse",Msg("EquipUseRequest",m=>{SetP(m,"EquipIndex",e0);SetP(m,"CharIndex",113L);}),"EquipUseResponse");
Console.WriteLine("  "+Q("select InvenIndex,SlotType,UseChar from EquipInfo where UseChar=113"));
long e1=(long)db.Ado.GetLong($"select InvenIndex from EquipInfo where Uid=2 and UseChar=0 and SlotType=(select SlotType from EquipInfo where InvenIndex={e0}) and InvenIndex<>{e0} limit 1");
Call(eqSvc,"EquipChange",Msg("EquipChangeRequest",m=>{SetP(m,"EquipIndex",e1);SetP(m,"CharIndex",113L);}),"EquipChangeResponse");
Console.WriteLine("  tras cambiar: "+Q("select InvenIndex,SlotType,UseChar from EquipInfo where UseChar=113")+$" (esperado solo {e1})");
Console.WriteLine("7) Desmontar equipado (debe rechazar) y quitar + desmontar:");
Call(eqSvc,"EquipBreak",Msg("EquipBreakRequest",m=>L(m,"InvenIndex").Add(e1)),"EquipBreakResponse");
Call(eqSvc,"EquipClear",Msg("EquipClearRequest",m=>{SetP(m,"EquipIndex",e1);SetP(m,"CharIndex",113L);}),"EquipClearResponse");
long b10=Bal(8,10);
Call(eqSvc,"EquipBreak",Msg("EquipBreakRequest",m=>L(m,"InvenIndex").Add(e1)),"EquipBreakResponse");
Console.WriteLine($"  mat10 {b10} -> {Bal(8,10)}; sigue existiendo: "+db.Ado.GetInt($"select count(*) from EquipInfo where InvenIndex={e1}"));
Console.WriteLine("8) Peticiones de controlador accesibles dentro de BatchRequest:");
var cd=asm.GetType("Bd2.Server.Controllers.Game.ControllerDispatch")!;
var lazy=cd.GetField("_actions",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
var map=(System.Collections.IDictionary)lazy.GetType().GetProperty("Value")!.GetValue(lazy)!;
var keys=map.Keys.Cast<string>().ToList();
Console.WriteLine($"  {keys.Count} acciones; incluye: "+string.Join(",",new[]{"CharLevelUp","CharClassUp","EquipUse","EquipUpgrade","EquipSequenceUpgrade","EquipBreak","CostumeNodeActivation","TalentSkillUpgrade","DeckSave","EquipMaking"}.Select(k=>k+(keys.Contains(k)?"✓":"✗"))));
