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
var cx=S("GameCharExtraService");
long w=Bal(8,9), m11=Bal(8,11), m12=Bal(8,12), g=Bal(4,0);
Console.WriteLine($"antes: {Q("select Id,Level,Exp from CharInfo where InvenIndex=146")}  agua9={w} mat11={m11} mat12={m12} oro={g}");
IMessage Req(params (int t,int id,int c)[] its)=>Msg("CharGrowthRequest",m=>{SetP(m,"InvenIndex",146L); foreach(var x in its) L(m,"ItemInfo").Add(Item(x.t,x.id,x.c));});
Console.WriteLine("1) 5 aguas sin materiales de ascenso (se queda en el máximo de su clase, 20):");
Console.WriteLine("   "+R(cx,"CharGrowth",Req((8,9,5)),"CharGrowthResponse").Substring(0,140));
Console.WriteLine("   "+Q("select Id,Level,Exp from CharInfo where InvenIndex=146"));
Console.WriteLine("2) 60 aguas + ascensos (11x1, 12x2, oro 3000):");
Console.WriteLine("   "+R(cx,"CharGrowth",Req((8,9,60),(8,11,1),(8,12,2),(4,0,3000)),"CharGrowthResponse").Substring(0,140));
Console.WriteLine($"   {Q("select Id,Level,Exp from CharInfo where InvenIndex=146")}  agua9 {w}->{Bal(8,9)} mat11 {m11}->{Bal(8,11)} mat12 {m12}->{Bal(8,12)} oro {g}->{Bal(4,0)}");
Console.WriteLine("3) Más agua de la que tienes: "+R(cx,"CharGrowth",Req((8,7,99999999),(4,0,9000)),"CharGrowthResponse"));
