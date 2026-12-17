using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using var fs = File.OpenRead(args[0]);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();
string Name(EntityHandle h) {
  try {
  switch (h.Kind) {
    case HandleKind.MethodDefinition: { var m = md.GetMethodDefinition((MethodDefinitionHandle)h); var t = md.GetTypeDefinition(m.GetDeclaringType()); return md.GetString(t.Name)+"::"+md.GetString(m.Name); }
    case HandleKind.MemberReference: { var m = md.GetMemberReference((MemberReferenceHandle)h); string p = m.Parent.Kind==HandleKind.TypeReference? md.GetString(md.GetTypeReference((TypeReferenceHandle)m.Parent).Name) : m.Parent.Kind==HandleKind.TypeDefinition? md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)m.Parent).Name):"?"; return p+"::"+md.GetString(m.Name); }
    case HandleKind.FieldDefinition: { var f = md.GetFieldDefinition((FieldDefinitionHandle)h); return md.GetString(md.GetTypeDefinition(f.GetDeclaringType()).Name)+"."+md.GetString(f.Name); }
    case HandleKind.MethodSpecification: return Name(md.GetMethodSpecification((MethodSpecificationHandle)h).Method);
  } } catch {} return h.Kind.ToString();
}
var opcodes = typeof(System.Reflection.Emit.OpCodes).GetFields().Select(f=>(System.Reflection.Emit.OpCode)f.GetValue(null)!).ToDictionary(o=>(ushort)o.Value);
foreach (var th in md.TypeDefinitions) {
  var t = md.GetTypeDefinition(th);
  if (md.GetString(t.Name) != args[1]) continue;
  foreach (var fh in t.GetFields()) { var f=md.GetFieldDefinition(fh); var dv=f.GetDefaultValue(); Console.WriteLine("FIELD "+md.GetString(f.Name)+(dv.IsNil?"":" = const")); }
  foreach (var mh in t.GetMethods()) {
    var m = md.GetMethodDefinition(mh);
    if (args.Length>2 && !System.Text.RegularExpressions.Regex.IsMatch(md.GetString(m.Name), args[2])) continue;
    Console.WriteLine("## "+md.GetString(m.Name));
    if (m.RelativeVirtualAddress==0) continue;
    var body = pe.GetMethodBody(m.RelativeVirtualAddress); var r = body.GetILReader();
    while (r.RemainingBytes>0) {
      ushort v = r.ReadByte(); if (v==0xFE) v = (ushort)(0xFE00|r.ReadByte());
      var op = opcodes[v];
      switch (op.OperandType) {
        case System.Reflection.Emit.OperandType.InlineString: Console.WriteLine("  ldstr "+md.GetUserString(MetadataTokens.UserStringHandle(r.ReadInt32()))); break;
        case System.Reflection.Emit.OperandType.InlineMethod: case System.Reflection.Emit.OperandType.InlineField: case System.Reflection.Emit.OperandType.InlineTok: case System.Reflection.Emit.OperandType.InlineType:
          { var tok = r.ReadInt32(); var h = MetadataTokens.EntityHandle(tok); if (op.OperandType!=System.Reflection.Emit.OperandType.InlineType) Console.WriteLine("  "+op.Name+" "+Name(h)); } break;
        case System.Reflection.Emit.OperandType.InlineI: Console.WriteLine("  "+op.Name+" "+r.ReadInt32()); break;
        case System.Reflection.Emit.OperandType.ShortInlineI: Console.WriteLine("  "+op.Name+" "+r.ReadSByte()); break;
        case System.Reflection.Emit.OperandType.InlineI8: r.ReadInt64(); break;
        case System.Reflection.Emit.OperandType.InlineR: r.ReadDouble(); break;
        case System.Reflection.Emit.OperandType.ShortInlineR: r.ReadSingle(); break;
        case System.Reflection.Emit.OperandType.InlineSwitch: { var n=r.ReadInt32(); for(int i=0;i<n;i++) r.ReadInt32(); } break;
        case System.Reflection.Emit.OperandType.InlineBrTarget: Console.WriteLine("  "+op.Name); r.ReadInt32(); break; case System.Reflection.Emit.OperandType.InlineSig: r.ReadInt32(); break;
        case System.Reflection.Emit.OperandType.ShortInlineBrTarget: case System.Reflection.Emit.OperandType.ShortInlineVar: r.ReadByte(); Console.WriteLine("  "+op.Name); break;
        case System.Reflection.Emit.OperandType.InlineVar: r.ReadUInt16(); break;
        case System.Reflection.Emit.OperandType.InlineNone: Console.WriteLine("  "+op.Name); break;
      }
    }
  }
}
