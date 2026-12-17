using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Reflection.Emit;
using var fs = File.OpenRead(args[0]);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();
var ops = typeof(OpCodes).GetFields().Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(o=>(ushort)o.Value);
string N(EntityHandle h){ try{ switch(h.Kind){
 case HandleKind.MethodDefinition:{var m=md.GetMethodDefinition((MethodDefinitionHandle)h);return md.GetString(md.GetTypeDefinition(m.GetDeclaringType()).Name)+"::"+md.GetString(m.Name);}
 case HandleKind.FieldDefinition:{var f=md.GetFieldDefinition((FieldDefinitionHandle)h);return md.GetString(md.GetTypeDefinition(f.GetDeclaringType()).Name)+"."+md.GetString(f.Name);}
 case HandleKind.MemberReference:{var m=md.GetMemberReference((MemberReferenceHandle)h);string p=m.Parent.Kind==HandleKind.TypeReference?md.GetString(md.GetTypeReference((TypeReferenceHandle)m.Parent).Name):"?";return p+"::"+md.GetString(m.Name);}
 case HandleKind.MethodSpecification: return N(md.GetMethodSpecification((MethodSpecificationHandle)h).Method);
}}catch{} return "";}
foreach (var th in md.TypeDefinitions){ var t=md.GetTypeDefinition(th);
 foreach(var mh in t.GetMethods()){ var m=md.GetMethodDefinition(mh); if(m.RelativeVirtualAddress==0) continue;
  var r=pe.GetMethodBody(m.RelativeVirtualAddress).GetILReader();
  try{ while(r.RemainingBytes>0){ ushort v=r.ReadByte(); if(v==0xFE) v=(ushort)(0xFE00|r.ReadByte()); var op=ops[v];
   switch(op.OperandType){
    case OperandType.InlineMethod: case OperandType.InlineField: { var n=N(MetadataTokens.EntityHandle(r.ReadInt32())); if(n==args[1]) Console.WriteLine(md.GetString(t.Name)+"::"+md.GetString(m.Name)+"  "+op.Name); break;}
    case OperandType.InlineSwitch:{var c=r.ReadInt32(); r.Offset+=4*c; break;}
    case OperandType.InlineI8: case OperandType.InlineR: r.Offset+=8; break;
    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: r.Offset+=1; break;
    case OperandType.InlineVar: r.Offset+=2; break;
    case OperandType.InlineNone: break;
    default: r.Offset+=4; break;}}}catch{}
 }}
