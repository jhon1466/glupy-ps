#:property TargetFramework=net8.0
#:package Google.Protobuf@3.28.2
using System.Reflection;
using Google.Protobuf.Reflection;
var asm = Assembly.LoadFrom("E:/Documentos/glupy-ps/src/GlupyPS.Server/bin/Debug/net8.0/GlupyPS.Server.dll");
var seen = new HashSet<string>();
void Dump(MessageDescriptor d, int depth){
  if(!seen.Add(d.Name)) return;
  Console.WriteLine(d.Name+" {");
  foreach(var f in d.Fields.InFieldNumberOrder())
    Console.WriteLine("  "+f.FieldNumber+" "+f.JsonName+" : "+(f.IsRepeated?"repeated ":"")+(f.FieldType==FieldType.Message?f.MessageType.Name:f.FieldType==FieldType.Enum?"enum "+f.EnumType.Name:f.FieldType.ToString()));
  Console.WriteLine("}");
  if(depth<3) foreach(var f in d.Fields.InFieldNumberOrder()) if(f.FieldType==FieldType.Message) Dump(f.MessageType, depth+1);
}
foreach(var n in args){ var t=asm.GetType("Bd2.Server.Common.Proto.Net."+n); if(t==null){Console.WriteLine("?? "+n);continue;} Dump((MessageDescriptor)t.GetProperty("Descriptor")!.GetValue(null)!,0); }
