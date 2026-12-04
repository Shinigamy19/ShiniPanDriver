// metadump - read-only .NET metadata inspector.
//
// Reads a managed assembly's metadata tables directly through
// System.Reflection.Metadata. It never loads the assembly, never runs a module
// initializer and never executes target code, so it is safe to point at vendor
// binaries. Output is deterministic and diffable.
//
// Usage: metadump <assembly.dll> [--filter <substring>]

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

if (args.Length < 1)
{
    Console.Error.WriteLine("usage: metadump <assembly.dll> [--filter <substring>]");
    return 2;
}

var path = args[0];
string? filter = null;
for (var i = 1; i < args.Length - 1; i++)
{
    if (args[i] == "--filter") filter = args[i + 1];
}

if (!File.Exists(path))
{
    Console.Error.WriteLine($"not found: {path}");
    return 2;
}

using var stream = File.OpenRead(path);
using var pe = new PEReader(stream);
if (!pe.HasMetadata)
{
    Console.Error.WriteLine("not a managed assembly (no CLI metadata)");
    return 3;
}

var md = pe.GetMetadataReader();
var provider = new NameProvider();

static bool Matches(string? filter, string text) =>
    filter is null || text.Contains(filter, StringComparison.OrdinalIgnoreCase);

var sb = new StringBuilder();

// ---- assembly identity -------------------------------------------------
if (md.IsAssembly)
{
    var asm = md.GetAssemblyDefinition();
    sb.AppendLine("=== ASSEMBLY ===");
    sb.AppendLine($"name     : {md.GetString(asm.Name)}");
    sb.AppendLine($"version  : {asm.Version}");
    sb.AppendLine($"culture  : {(asm.Culture.IsNil ? "-" : md.GetString(asm.Culture))}");
    sb.AppendLine($"flags    : {asm.Flags}");
    sb.AppendLine($"module   : {md.GetString(md.GetModuleDefinition().Name)}");
    sb.AppendLine($"mvid     : {md.GetGuid(md.GetModuleDefinition().Mvid)}");
    sb.AppendLine();
}

// ---- enums (name + member values) --------------------------------------
sb.AppendLine("=== ENUMS ===");
foreach (var tdh in md.TypeDefinitions)
{
    var td = md.GetTypeDefinition(tdh);
    if (!IsEnum(md, td)) continue;

    var typeName = FullName(md, td);
    if (!Matches(filter, typeName)) continue;

    var underlying = UnderlyingType(md, td, provider);
    sb.AppendLine($"[{typeName}] ({underlying})");
    foreach (var fh in td.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        var fieldName = md.GetString(f.Name);
        if (fieldName == "value__") continue;

        var raw = ConstantText(md, f);
        sb.AppendLine($"  {fieldName,-36} = {raw}");
    }
    sb.AppendLine();
}

// ---- types with fields -------------------------------------------------
sb.AppendLine("=== TYPES ===");
foreach (var tdh in md.TypeDefinitions)
{
    var td = md.GetTypeDefinition(tdh);
    var typeName = FullName(md, td);
    if (!Matches(filter, typeName)) continue;

    var kind = IsEnum(md, td) ? "enum" : (IsValueType(md, td) ? "struct" : "class");
    var baseName = TypeRefName(md, td.BaseType);
    sb.AppendLine($"[{kind}] {typeName} : {baseName}");
    sb.AppendLine($"  attrs: {td.Attributes}");

    foreach (var fh in td.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        string fieldType;
        try { fieldType = f.DecodeSignature(provider, null); }
        catch (Exception ex) { fieldType = $"<undecoded: {ex.GetType().Name}>"; }

        // Compile-time constants (const fields) carry their value in the Constant
        // table; static readonly fields do not and are initialised in .cctor.
        var constant = f.GetDefaultValue().IsNil ? null : ConstantText(md, f);
        var suffix = constant is null ? "" : $"  = {constant}";
        sb.AppendLine($"  field {fieldType,-34} {md.GetString(f.Name)}{suffix}");
    }

    foreach (var ph in td.GetProperties())
    {
        var p = md.GetPropertyDefinition(ph);
        string propType;
        try
        {
            var sig = p.DecodeSignature(provider, null);
            propType = sig.ReturnType;
        }
        catch { propType = "?"; }
        sb.AppendLine($"  prop  {propType,-34} {md.GetString(p.Name)}");
    }

    sb.AppendLine();
}

// ---- methods -----------------------------------------------------------
sb.AppendLine("=== METHODS ===");
foreach (var tdh in md.TypeDefinitions)
{
    var td = md.GetTypeDefinition(tdh);
    var typeName = FullName(md, td);
    foreach (var mh in td.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        var sigText = $"{typeName}.{md.GetString(m.Name)}";
        if (!Matches(filter, sigText)) continue;

        string rendered;
        try
        {
            var sig = m.DecodeSignature(provider, null);
            var ps = string.Join(", ", sig.ParameterTypes);
            rendered = $"{sig.ReturnType} ({ps})";
        }
        catch { rendered = "(signature undecoded)"; }

        sb.AppendLine($"  {sigText}");
        var ilSize = 0;
        if (m.RelativeVirtualAddress != 0)
        {
            try { ilSize = pe.GetMethodBody(m.RelativeVirtualAddress).Size; } catch { ilSize = -1; }
        }
        sb.AppendLine($"      sig    : {rendered}");
        sb.AppendLine($"      rva    : 0x{m.RelativeVirtualAddress:X4}  ilsize: {ilSize}");
    }
}

Console.Out.Write(sb.ToString());
return 0;

// ---- helpers -----------------------------------------------------------

static string FullName(MetadataReader md, TypeDefinition td)
{
    var ns = md.GetString(td.Namespace);
    var name = md.GetString(td.Name);
    var declared = td.GetDeclaringType();
    if (!declared.IsNil)
    {
        var outer = FullName(md, md.GetTypeDefinition(declared));
        return $"{outer}+{name}";
    }
    return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
}

static string TypeRefName(MetadataReader md, EntityHandle handle)
{
    if (handle.IsNil) return "-";
    switch (handle.Kind)
    {
        case HandleKind.TypeDefinition:
            {
                var td = md.GetTypeDefinition((TypeDefinitionHandle)handle);
                return FullName(md, td);
            }
        case HandleKind.TypeReference:
            {
                var tr = md.GetTypeReference((TypeReferenceHandle)handle);
                var ns = md.GetString(tr.Namespace);
                var n = md.GetString(tr.Name);
                return string.IsNullOrEmpty(ns) ? n : $"{ns}.{n}";
            }
        default:
            return $"{handle.Kind}";
    }
}

static bool IsEnum(MetadataReader md, TypeDefinition td)
{
    if (td.BaseType.IsNil || td.BaseType.Kind != HandleKind.TypeReference) return false;
    var tr = md.GetTypeReference((TypeReferenceHandle)td.BaseType);
    return md.GetString(tr.Namespace) == "System" && md.GetString(tr.Name) == "Enum";
}

static bool IsValueType(MetadataReader md, TypeDefinition td)
{
    if (td.BaseType.IsNil || td.BaseType.Kind != HandleKind.TypeReference) return false;
    var tr = md.GetTypeReference((TypeReferenceHandle)td.BaseType);
    return md.GetString(tr.Namespace) == "System" && md.GetString(tr.Name) == "ValueType";
}

static string UnderlyingType(MetadataReader md, TypeDefinition td, NameProvider provider)
{
    foreach (var fh in td.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        if (md.GetString(f.Name) == "value__")
        {
            try { return f.DecodeSignature(provider, null); } catch { return "?"; }
        }
    }
    return "?";
}

static string FormatInt(int v) => v < 0
    ? $"{v}  (0x{(uint)v:X8})"
    : $"{v}  (0x{v:X})";

static string FormatUInt(uint v) => $"{v}  (0x{v:X})";

static string ConstantText(MetadataReader md, FieldDefinition f)
{
    var ch = f.GetDefaultValue();
    if (ch.IsNil) return "<no constant>";
    var c = md.GetConstant(ch);
    var reader = md.GetBlobReader(c.Value);
    try
    {
        return c.TypeCode switch
        {
            ConstantTypeCode.Boolean => reader.ReadBoolean().ToString(),
            ConstantTypeCode.Char => reader.ReadChar().ToString(),
            ConstantTypeCode.SByte => reader.ReadSByte().ToString(),
            ConstantTypeCode.Byte => FormatUInt(reader.ReadByte()),
            ConstantTypeCode.Int16 => reader.ReadInt16().ToString(),
            ConstantTypeCode.UInt16 => FormatUInt(reader.ReadUInt16()),
            ConstantTypeCode.Int32 => FormatInt(reader.ReadInt32()),
            ConstantTypeCode.UInt32 => FormatUInt(reader.ReadUInt32()),
            ConstantTypeCode.Int64 => reader.ReadInt64().ToString(),
            ConstantTypeCode.UInt64 => reader.ReadUInt64().ToString(),
            ConstantTypeCode.Single => reader.ReadSingle().ToString("R"),
            ConstantTypeCode.Double => reader.ReadDouble().ToString("R"),
            ConstantTypeCode.String => $"\"{reader.ReadUTF16(reader.Length)}\"",
            ConstantTypeCode.NullReference => "null",
            _ => $"<{c.TypeCode}>"
        };
    }
    catch (Exception ex)
    {
        return $"<undecoded: {ex.GetType().Name}>";
    }
}

sealed class NameProvider : ISignatureTypeProvider<string, object?>
{
    public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[{new string(',', shape.Rank - 1)}]";
    public string GetByReferenceType(string elementType) => $"ref {elementType}";
    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
    public string GetGenericInstantiation(string genericType, System.Collections.Immutable.ImmutableArray<string> typeArguments)
        => $"{genericType}<{string.Join(", ", typeArguments)}>";
    public string GetGenericMethodParameter(object? genericContext, int index) => $"!!{index}";
    public string GetGenericTypeParameter(object? genericContext, int index) => $"!{index}";
    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
    public string GetPinnedType(string elementType) => elementType;
    public string GetPointerType(string elementType) => $"{elementType}*";
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

    public string GetSZArrayType(string elementType) => $"{elementType}[]";

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        var td = reader.GetTypeDefinition(handle);
        var ns = reader.GetString(td.Namespace);
        var n = reader.GetString(td.Name);
        return string.IsNullOrEmpty(ns) ? n : $"{ns}.{n}";
    }

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        var tr = reader.GetTypeReference(handle);
        var ns = reader.GetString(tr.Namespace);
        var n = reader.GetString(tr.Name);
        return string.IsNullOrEmpty(ns) ? n : $"{ns}.{n}";
    }

    public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => "typespec";
}
