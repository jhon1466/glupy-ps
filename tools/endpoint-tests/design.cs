#:property TargetFramework=net8.0
#:package Google.Protobuf@3.28.2
#:package Microsoft.Data.Sqlite@8.*
using System.Reflection;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Microsoft.Data.Sqlite;
var asm = Assembly.LoadFrom("E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0/GlupyPS.Server.dll");
var fmt = new JsonFormatter(JsonFormatter.Settings.Default.WithFormatDefaultValues(true));
using var con = new SqliteConnection("Data Source=E:/Documentos/glupy-ps/server/design_dbs/common_v1.db;Mode=ReadOnly"); con.Open();
foreach (var t in args) {
  var type = asm.GetType("Bd2.Server.Common.Proto.Design.common."+t);
  if (type==null){Console.WriteLine("?? "+t);continue;}
  var d=(MessageDescriptor)type.GetProperty("Descriptor")!.GetValue(null)!;
  Console.WriteLine("== "+t+": "+string.Join(", ", d.Fields.InFieldNumberOrder().Select(f=>f.JsonName+(f.IsRepeated?"[]":"")+(f.FieldType==FieldType.Message?":"+f.MessageType.Name:""))));
  using var cmd=con.CreateCommand(); cmd.CommandText=$"select ProtoBuf from \"{t}\" limit 2";
  using var r=cmd.ExecuteReader();
  while(r.Read()){ var m=d.Parser.ParseFrom((byte[])r[0]); Console.WriteLine("   "+fmt.Format(m)); }
}
