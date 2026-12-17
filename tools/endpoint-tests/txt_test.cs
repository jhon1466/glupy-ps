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
var ntm = asm.GetType("Bd2.Server.Common.Managers.NameTextManager")!;
var mi = ntm.GetMethods().First(m=>m.Name=="GetText" && m.GetParameters().Length==2);
foreach (var e in Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText("eff_ids.json"))) {
  string en=""; foreach(var lang in new[]{"en-US","en","EN","zh-CN"}){ try{ en=(string)mi.Invoke(null,new object[]{(int)e[4]!,lang})!; if(!string.IsNullOrEmpty(en)&&!en.StartsWith("ID")) break;}catch{} }
  Console.WriteLine($"type {e[0]} id {e[1]} v1 {e[2]} v2 {e[3]}: {en}");
}
