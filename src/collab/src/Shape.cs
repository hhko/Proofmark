// 시제품: 제품의 모양의 열쇠.
#nullable disable
#pragma warning disable
using System.Reflection; using System.Reflection.Emit; using System.Reflection.Metadata; using System.Reflection.Metadata.Ecma335; using System.Reflection.PortableExecutable; using System.Security.Cryptography; using System.Text;
namespace Proofmark.Cli;
class Shape(byte[] image)
{
    static readonly Dictionary<int, OpCode> Ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => (int)(ushort)o.Value);
    readonly PEReader pe = new(new MemoryStream(image)); MetadataReader r; readonly StringBuilder o = new(); readonly HashSet<EntityHandle> seen = []; readonly Queue<EntityHandle> queue = new();
    string S(StringHandle h) => r.GetString(h); string B(BlobHandle h) => h.IsNil ? "-" : Convert.ToHexString(r.GetBlobBytes(h));
    public string Text()
    {
        r = pe.GetMetadataReader(); var a = r.GetAssemblyDefinition(); o.Append($"A {S(a.Name)} {a.Version}\n"); Attributes(a.GetCustomAttributes()); Attributes(r.GetModuleDefinition().GetCustomAttributes());
        foreach (var h in r.AssemblyReferences) { }  // 본문만 쓰는 참조도 여기 든다. 남는 것이 가리키는 이름에 어셈블리가 붙으므로 따로 넣지 않는다.
        foreach (var h in r.ManifestResources) { var m = r.GetManifestResource(h); o.Append($"R {S(m.Name)} {m.Attributes}"); if (m.Implementation.IsNil) unsafe_(m); o.Append('\n'); }
        foreach (var h in r.TypeDefinitions) if (!Generated(h)) Type(h, true);
        while (queue.TryDequeue(out var h)) if (h.Kind == HandleKind.MethodDefinition) Method((MethodDefinitionHandle)h, true); else if (h.Kind == HandleKind.FieldDefinition) Field((FieldDefinitionHandle)h); else Type((TypeDefinitionHandle)h, false);
        return o.ToString();
    }
    void unsafe_(ManifestResource m) { var d = pe.GetSectionData(pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress).GetReader((int)m.Offset, 4); var n = d.ReadInt32(); o.Append(Convert.ToHexString(SHA256.HashData(pe.GetSectionData(pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress).GetReader((int)m.Offset + 4, n).ReadBytes(n)))); }
    bool Marked(CustomAttributeHandleCollection c) => c.Any(h => Name(r.GetCustomAttribute(h).Constructor) is var n && (n.Contains("CompilerServices.CompilerGeneratedAttribute") || n.Contains("GeneratedCodeAttribute")));
    bool Generated(TypeDefinitionHandle h) { for (; !h.IsNil; h = r.GetTypeDefinition(h).GetDeclaringType()) { var t = r.GetTypeDefinition(h); if ((S(t.Name).StartsWith('<') && S(t.Name) != "<Module>") || Marked(t.GetCustomAttributes())) return true; } return false; }
    bool Written(MethodDefinition m) => m.RelativeVirtualAddress != 0 && (m.ImplAttributes & MethodImplAttributes.CodeTypeMask) == 0 && S(m.Name) is not (".ctor" or ".cctor") and var n && !n.StartsWith('<') && !Marked(m.GetCustomAttributes()) && !Generated(m.GetDeclaringType());
    void Type(TypeDefinitionHandle h, bool whole)
    {
        if (!seen.Add(h)) return; var t = r.GetTypeDefinition(h); var l = t.GetLayout();
        o.Append($"T {Name(h)} {t.Attributes} : {Name(t.BaseType)} {l.Size} {l.PackingSize} [{string.Join(',', t.GetInterfaceImplementations().Select(i => Name(r.GetInterfaceImplementation(i).Interface)))}]\n"); Attributes(t.GetCustomAttributes()); Generics(t.GetGenericParameters());
        foreach (var i in t.GetMethodImplementations()) { var m = r.GetMethodImplementation(i); o.Append($"  I {Name(m.MethodBody)} = {Name(m.MethodDeclaration)}\n"); }
        if (!whole) { foreach (var m in t.GetMethods()) if (S(r.GetMethodDefinition(m).Name) == ".cctor") Reach(m); return; }
        foreach (var f in t.GetFields()) if (!S(r.GetFieldDefinition(f).Name).StartsWith('<') || S(r.GetFieldDefinition(f).Name).EndsWith("k__BackingField")) Field(f);
        foreach (var m in t.GetMethods()) if (!S(r.GetMethodDefinition(m).Name).StartsWith('<') || S(r.GetMethodDefinition(m).Name) == "<Clone>$") Method(m, false);
        foreach (var p in t.GetProperties()) { var d = r.GetPropertyDefinition(p); o.Append($"  P {S(d.Name)} {d.Attributes} {Sig(d.Signature)} {Constant(d.GetDefaultValue())}\n"); Attributes(d.GetCustomAttributes()); }
        foreach (var e in t.GetEvents()) { var d = r.GetEventDefinition(e); o.Append($"  E {S(d.Name)} {d.Attributes} {Name(d.Type)}\n"); Attributes(d.GetCustomAttributes()); }
    }
    void Field(FieldDefinitionHandle h)
    {
        if (!seen.Add(h)) return; var f = r.GetFieldDefinition(h); o.Append($"  F {Name(h)} {f.Attributes} {Sig(f.Signature)} {Constant(f.GetDefaultValue())} {f.GetOffset()} {B(f.GetMarshallingDescriptor())}");
        if (f.GetRelativeVirtualAddress() is var v and not 0) { var n = r.GetTypeDefinition((TypeDefinitionHandle)new Sizes().First(r, f)).GetLayout().Size; o.Append(' ').Append(Convert.ToHexString(pe.GetSectionData(v).GetReader(0, n).ReadBytes(n))); }
        o.Append('\n'); Attributes(f.GetCustomAttributes());
    }
    class Sizes { public EntityHandle First(MetadataReader r, FieldDefinition f) { var b = r.GetBlobReader(f.Signature); b.ReadByte(); return b.ReadByte() == 0x11 ? b.ReadTypeHandle() : throw new BadImageFormatException("rva of a primitive"); } }
    void Method(MethodDefinitionHandle h, bool reached)
    {
        if (!seen.Add(h)) return; var m = r.GetMethodDefinition(h); o.Append($"  M {Name(h)} {m.Attributes} {m.ImplAttributes}\n"); Attributes(m.GetCustomAttributes()); Generics(m.GetGenericParameters());
        foreach (var p in m.GetParameters()) { var d = r.GetParameter(p); o.Append($"    p {d.SequenceNumber} {S(d.Name)} {d.Attributes} {Constant(d.GetDefaultValue())}\n"); Attributes(d.GetCustomAttributes()); }
        if (m.RelativeVirtualAddress == 0) return; if (Written(m)) { o.Append("    stub\n"); return; } Body(m);
    }
    void Body(MethodDefinition m)
    {
        var b = pe.GetMethodBody(m.RelativeVirtualAddress); if (!b.LocalSignature.IsNil) o.Append("    l ").Append(Sig(r.GetStandaloneSignature(b.LocalSignature).Signature)).Append('\n');
        foreach (var x in b.ExceptionRegions) o.Append($"    x {x.Kind} {x.TryOffset} {x.TryLength} {x.HandlerOffset} {x.HandlerLength} {x.FilterOffset} {Name(x.CatchType)}\n");
        var il = b.GetILReader(); o.Append("    ");
        while (il.RemainingBytes > 0)
        {
            int c = il.ReadByte(); if (c == 0xFE) c = 0xFE00 | il.ReadByte(); var op = Ops[c]; o.Append(op.Name);
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: o.Append(' ').Append(il.ReadByte()); break;
                case OperandType.InlineVar: o.Append(' ').Append(il.ReadInt16()); break;
                case OperandType.InlineI8 or OperandType.InlineR: o.Append(' ').Append(il.ReadInt64()); break;
                case OperandType.InlineI or OperandType.InlineBrTarget or OperandType.ShortInlineR: o.Append(' ').Append(il.ReadInt32()); break;
                case OperandType.InlineString: o.Append(' ').Append(System.Text.Json.JsonSerializer.Serialize(r.GetUserString(MetadataTokens.UserStringHandle(il.ReadInt32() & 0xFFFFFF)))); break;
                case OperandType.InlineSwitch: var n = il.ReadInt32(); for (var i = 0; i < n; i++) o.Append(' ').Append(il.ReadInt32()); break;
                default: var t = MetadataTokens.EntityHandle(il.ReadInt32()); o.Append(' ').Append(Name(t)); Reach(t); break;
            }
            o.Append("; ");
        }
        o.Append('\n');
    }
    // 남는 본문이 컴파일러가 만든 것에 닿으면 그것도 넣는다.
    void Reach(EntityHandle h)
    {
        switch (h.Kind)
        {
            case HandleKind.MethodDefinition: var m = r.GetMethodDefinition((MethodDefinitionHandle)h); if (S(m.Name).StartsWith('<') || Generated(m.GetDeclaringType())) { queue.Enqueue(h); Reach(m.GetDeclaringType()); } break;
            case HandleKind.FieldDefinition: var f = r.GetFieldDefinition((FieldDefinitionHandle)h); if (S(f.Name).StartsWith('<') || Generated(f.GetDeclaringType())) { queue.Enqueue(h); Reach(f.GetDeclaringType()); } break;
            case HandleKind.TypeDefinition: if (Generated((TypeDefinitionHandle)h)) queue.Enqueue(h); break;
            case HandleKind.MemberReference: var p = r.GetMemberReference((MemberReferenceHandle)h).Parent; if (p.Kind == HandleKind.TypeSpecification) Spec(p); 
                // 제네릭인 만든 형식의 멤버: 이름으로 찾는다
                break;
            case HandleKind.MethodSpecification: Reach(r.GetMethodSpecification((MethodSpecificationHandle)h).Method); break;
            case HandleKind.TypeSpecification: Spec(h); break;
        }
    }
    void Spec(EntityHandle h) { foreach (var t in Tokens(r.GetTypeSpecification((TypeSpecificationHandle)h).Signature)) if (t.Kind == HandleKind.TypeDefinition && Generated((TypeDefinitionHandle)t)) { queue.Enqueue(t); foreach (var m in r.GetTypeDefinition((TypeDefinitionHandle)t).GetMethods()) queue.Enqueue(m); } }
    void Generics(GenericParameterHandleCollection c) { foreach (var h in c) { var g = r.GetGenericParameter(h); o.Append($"    g {S(g.Name)} {g.Attributes} {string.Join(',', g.GetConstraints().Select(k => Name(r.GetGenericParameterConstraint(k).Type)))}\n"); Attributes(g.GetCustomAttributes()); } }
    void Attributes(CustomAttributeHandleCollection c) { foreach (var h in c) { var a = r.GetCustomAttribute(h); o.Append($"    @ {Name(a.Constructor)} {B(a.Value)}\n"); } }
    string Constant(ConstantHandle h) => h.IsNil ? "" : r.GetConstant(h) is var c ? c.TypeCode + B(c.Value) : "";
    string Name(EntityHandle h)
    {
        if (h.IsNil) return "-";
        switch (h.Kind)
        {
            case HandleKind.TypeDefinition: var t = r.GetTypeDefinition((TypeDefinitionHandle)h); return t.GetDeclaringType() is { IsNil: false } d ? Name(d) + "+" + S(t.Name) : S(t.Namespace) + "." + S(t.Name);
            case HandleKind.TypeReference: var f = r.GetTypeReference((TypeReferenceHandle)h); return (f.ResolutionScope.Kind == HandleKind.AssemblyReference ? r.GetAssemblyReference((AssemblyReferenceHandle)f.ResolutionScope) is var x ? "[" + S(x.Name) + " " + x.Version + "]" : "" : f.ResolutionScope.Kind == HandleKind.TypeReference ? Name(f.ResolutionScope) + "+" : "") + S(f.Namespace) + "." + S(f.Name);
            case HandleKind.TypeSpecification: return Sig(r.GetTypeSpecification((TypeSpecificationHandle)h).Signature, null, true);
            case HandleKind.MethodDefinition: var m = r.GetMethodDefinition((MethodDefinitionHandle)h); return Name(m.GetDeclaringType()) + "::" + S(m.Name) + Sig(m.Signature);
            case HandleKind.FieldDefinition: var g = r.GetFieldDefinition((FieldDefinitionHandle)h); return Name(g.GetDeclaringType()) + "::" + S(g.Name);
            case HandleKind.MemberReference: var e = r.GetMemberReference((MemberReferenceHandle)h); return Name(e.Parent) + "::" + S(e.Name) + Sig(e.Signature);
            case HandleKind.MethodSpecification: var p = r.GetMethodSpecification((MethodSpecificationHandle)h); return Name(p.Method) + "<" + Sig(p.Signature) + ">";
            case HandleKind.StandaloneSignature: return Sig(r.GetStandaloneSignature((StandaloneSignatureHandle)h).Signature);
            default: return h.Kind.ToString();
        }
    }
    // 서명의 바이트를, 토큰만 이름으로 바꿔 적는다.
    IEnumerable<EntityHandle> Tokens(BlobHandle h) { List<EntityHandle> t = []; Sig(h, t, true); return t; }
    string Sig(BlobHandle h, List<EntityHandle> tokens = null, bool type = false)
    {
        var b = r.GetBlobReader(h); var s = new StringBuilder("("); var head = b.ReadByte(); s.Append(head).Append(' '); var kind = head & 0xF; 
        void T()
        {
            var c = b.ReadCompressedInteger(); s.Append(c).Append(' ');
            switch (c)
            {
                case 0x0F or 0x10 or 0x1D or 0x45: T(); break;
                case 0x11 or 0x12: var t = b.ReadTypeHandle(); tokens?.Add(t); s.Append(Name(t)).Append(' '); break;
                case 0x13 or 0x1E: s.Append(b.ReadCompressedInteger()).Append(' '); break;
                case 0x14: T(); for (var k = 0; k < 1; k++) { s.Append(b.ReadCompressedInteger()).Append(' '); for (var z = 0; z < 2; z++) { var n = b.ReadCompressedInteger(); s.Append(n).Append(' '); while (n-- > 0) s.Append(b.ReadCompressedInteger()).Append(' '); } } break;
                case 0x15: T(); { var n = b.ReadCompressedInteger(); s.Append(n).Append(' '); while (n-- > 0) T(); } break;
                case 0x1B: M(b.ReadByte()); break;
                case 0x1F or 0x20: var u = b.ReadTypeHandle(); s.Append(Name(u)).Append(' '); T(); break;
            }
        }
        void M(byte x) { s.Append(x).Append(' '); if ((x & 0x10) != 0) s.Append(b.ReadCompressedInteger()).Append(' '); var n = b.ReadCompressedInteger(); s.Append(n).Append(' '); T(); while (n-- > 0) T(); }
        if (type) { b.Reset(); T(); } else if (kind == 6) T(); else if (kind is 7 or 10) { var n = b.ReadCompressedInteger(); s.Append(n).Append(' '); while (n-- > 0) T(); }
        else if (kind == 8 || kind <= 5) { b.Reset(); M(b.ReadByte()); } else { b.Reset(); T(); }
        return s.Append(')').ToString();
    }
}
