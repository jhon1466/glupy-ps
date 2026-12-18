#:sdk Microsoft.NET.Sdk.Web
#:property TargetFramework=net8.0
#:property PublishAot=false
#:package SqlSugarCore@5.1.4.*
#:package Google.Protobuf@3.28.2
#:package Newtonsoft.Json@13.*
#:package AutoMapper@13.0.1
using System.Reflection;
using SqlSugar;
using Google.Protobuf;
var B="E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0";
var asm=Assembly.LoadFrom(B+"/GlupyPS.Server.dll");
AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{var p=Path.Combine(B,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};
var db=new SqlSugarClient(new ConnectionConfig{ConnectionString="Data Source="+args[0],DbType=DbType.Sqlite,IsAutoCloseConnection=true,InitKeyType=InitKeyType.Attribute});
var prof=(AutoMapper.Profile)Activator.CreateInstance(asm.GetType("Bd2.Server.Config.CustomProfile")!)!;
var mapper=new AutoMapper.MapperConfiguration(c=>c.AddProfile(prof)).CreateMapper();
var t=asm.GetType("Bd2.Server.Services.Game.GameDeckInfoService")!; var ctor=t.GetConstructors()[0];
var svc=ctor.Invoke(ctor.GetParameters().Select(p=>p.ParameterType.IsAssignableFrom(db.GetType())?(object)db:p.ParameterType==typeof(AutoMapper.IMapper)?mapper:null).ToArray());
void Show(string l){Console.WriteLine(l+": "+string.Join(" ",db.Ado.SqlQuery<dynamic>("select Sequence,CharInvenIndex,Position from DeckInfo where Uid=1 order by Sequence").Select(r=>$"[{r.Sequence}:{r.CharInvenIndex}@{r.Position}]")));}
Show("antes");
var r=t.GetMethod("DeckInfo")!.Invoke(svc,new object[]{"","1"})!;
Console.WriteLine("errorType="+(r.GetType().GetField("errorType")?.GetValue(r)??r.GetType().GetProperty("errorType")?.GetValue(r)));
Show("despues");
r=t.GetMethod("DeckInfo")!.Invoke(svc,new object[]{"","1"})!; Show("2a vez");
