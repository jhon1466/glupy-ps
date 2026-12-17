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


object Make(Type t){ var c=t.GetConstructors().OrderByDescending(x=>x.GetParameters().Length).First();
  return c.Invoke(c.GetParameters().Select(p=>{ var pt=p.ParameterType; if(pt.IsAssignableFrom(db.GetType())) return (object)db; if(pt==typeof(AutoMapper.IMapper)) return mapper; if(pt.IsGenericType && pt.GetGenericTypeDefinition()==typeof(Microsoft.Extensions.Logging.ILogger<>)) return Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(pt.GetGenericArguments()));
    if(pt.IsInterface && pt.Namespace!=null && pt.Namespace.StartsWith("Bd2")){ Type[] all; try{all=asm.GetTypes();}catch(ReflectionTypeLoadException e){all=e.Types.Where(x=>x!=null).ToArray()!;} var impl=all.FirstOrDefault(x=>x.IsClass&&!x.IsAbstract&&pt.IsAssignableFrom(x)); return impl==null?null:Make(impl);} return null; }).ToArray()); }
var talSvc=Make(asm.GetType("Bd2.Server.Services.Game.GameTalentServer")!);
var usrSvc=Make(asm.GetType("Bd2.Server.Services.Game.GameUserService")!);
Console.WriteLine("A) Subir talento sin experiencia llena (rechaza) y con ella (cobra):");
db.Ado.ExecuteCommand("update CharInfo set TalentLevel=1, TalentExp=0 where InvenIndex=113");
Call(talSvc,"TalentSkillUpgrade",Msg("TalentSkillUpgradeRequest",m=>SetP(m,"InvenIndex",113L)),"TalentSkillUpgradeResponse");
long tc=0; db.Ado.ExecuteCommand("insert into CharInfo (Uid,Id,Hp,Level,CostumeId,Exp,UseCostume,TalentLevel,TalentExp,SolidarityReward,ExpiryTime,ConnectPotentialCostume,UniqueCharId) select 2,10,100,1,0,0,0,1,100000,0,0,0,0"); Console.WriteLine($"  material 3 antes: {Bal(8,3)}"); ops.GetMethod("Grant")!.Invoke(null,new object[]{db,2L,8,3,5}); long ga=Bal(4,0);
foreach(var ci in db.Ado.SqlQuery<long>("select max(InvenIndex) from CharInfo")){
  if(Call(talSvc,"TalentSkillUpgrade",Msg("TalentSkillUpgradeRequest",m=>SetP(m,"InvenIndex",ci)),"TalentSkillUpgradeResponse")!=null){tc=ci;break;} }
Console.WriteLine($"  personaje {tc}: {Q($"select TalentLevel from CharInfo where InvenIndex={tc}")}; oro {ga} -> {Bal(4,0)}; material 3 = {Bal(8,3)} (de 5)");
Console.WriteLine("B) Abrir más cajas de las que tienes (rechaza):");
var box=db.Ado.SqlQuery<dynamic>("select InvenIndex,Id,Count from ItemInfo where Uid=2 and Type=9 and Count>0 limit 1").FirstOrDefault();
if(box!=null){ long bi=(long)box.InvenIndex; int bc=(int)(long)box.Count;
 Call(usrSvc,"UseRandomBox",Msg("UseRandomBoxRequest",m=>{SetP(m,"InvenIndex",bi);SetP(m,"UseCount",bc+1);}),"UseRandomBoxResponse");
 Call(usrSvc,"UseRandomBox",Msg("UseRandomBoxRequest",m=>{SetP(m,"InvenIndex",bi);SetP(m,"UseCount",1);}),"UseRandomBoxResponse");
 Console.WriteLine($"  cajas {bc} -> {Q($"select Count from ItemInfo where InvenIndex={bi}")}"); } else Console.WriteLine("  (no hay cajas en la cuenta)");
Console.WriteLine("C) Correo: cobrar dos veces el mismo:");
db.Ado.ExecuteCommand("insert into MailInfo (Uid,Type,MailId,RewardExpireTime,ItemType,ItemId,ItemCount,IsOpen,OpenTime,CreateTime,HistoryDeleteTime,IsCash) values (2,0,0,0,4,0,777,0,0,0,0,0)");
long mid=db.Ado.GetLong("select max(InvenIndex) from MailInfo"); long gm=Bal(4,0);
for(int i=0;i<2;i++){ var r=((dynamic)usrSvc.GetType().GetMethod("MailOpen")!.Invoke(usrSvc,new object[]{Msg("MailOpenRequest",m=>L(m,"InvenIndex").Add(mid)),"2"})!).Result; }
Console.WriteLine($"  oro {gm} -> {Bal(4,0)} (esperado +777 una sola vez)");
var cm=asm.GetType("Bd2.Server.Common.Managers.CharManager")!; var cdata=cm.GetMethod("GetCharData")!.Invoke(null,new object[]{10});
Console.WriteLine("DEBUG chardata="+(cdata==null?"null":GetP(cdata,"TalentId").ToString()));
var tm=asm.GetType("Bd2.Server.Common.Managers.TalentManager")!; var tal=tm.GetMethod("GetTalent")!.Invoke(null,new object[]{605});
Console.WriteLine("DEBUG talent="+(tal==null?"null":GetP(tal,"MaxLevel")+" grp "+GetP(tal,"GrowthGroupId")));
var gr=tm.GetMethod("GetTalentGrowth")!.Invoke(null,new object[]{605,1}); Console.WriteLine("DEBUG growth="+(gr==null?"null":GetP(gr,"NeedExp").ToString()));
Console.WriteLine("DEBUG row "+Q("select InvenIndex,Uid,Id,TalentLevel,TalentExp from CharInfo where Id=10"));
