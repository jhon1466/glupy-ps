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
Type[] all; try { all=asm.GetTypes(); } catch (ReflectionTypeLoadException ex) { all=ex.Types.Where(t=>t!=null).ToArray()!; }
bool IsDao(Type t){ try { return t.IsClass && (t.FullName??"").StartsWith("Bd2.Server.DAO.") && t.GetCustomAttributes().Any(a=>a.GetType().Name=="SugarTable"); } catch { return false; } }
var names = all.Where(t=>t!=null && IsDao(t)).Select(t=>t.Name).ToArray();
int bad=0; foreach (var n in names) { var t=all.First(x=>x!=null && x.Name==n); if(t==null) continue; try { db.CodeFirst.InitTables(t); } catch (Exception e) { bad++; Console.WriteLine("FALLA " + n + ": " + e.Message.Substring(0, Math.Min(150, e.Message.Length))); } }
Console.WriteLine($"tablas: {names.Length}, fallos: {bad}");
