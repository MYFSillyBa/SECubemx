using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ESP32CubeMX.Core;

public sealed record SchematicPin(string Number, string Name, string? Net);

public sealed record SchematicComponent(
    string Reference,
    string Name,
    string? Footprint,
    IReadOnlyList<SchematicPin> Pins,
    IReadOnlyDictionary<string, string> Attributes)
{
    public string DeviceName => Attributes.TryGetValue("DeviceName", out string? zhi) ? zhi : "";
    public string Value => Attributes.TryGetValue("Value", out string? zhi) ? zhi : "";
}

public sealed record SchematicNet(string Name, IReadOnlyList<string> Nodes);

public sealed class SchematicSnapshot
{
    public string Schema { get; init; } = SchematicSnapshotReader.Schema;
    public string ProjectId { get; init; } = "";
    public string ProjectName { get; init; } = "";
    public string SchematicUuid { get; init; } = "";
    public string ClientVersion { get; init; } = "";
    public DateTimeOffset CapturedAt { get; init; }
    public IReadOnlyList<SchematicComponent> Components { get; init; } = [];
    public IReadOnlyList<SchematicNet> Nets { get; init; } = [];
    public string Hash { get; init; } = "";
}

/// <summary>Reads the versioned JSON snapshot produced by ESP32CubeMX Connector for JLCEDA Pro.</summary>
public static class SchematicSnapshotReader
{
    public const string Schema = "esp32cubemx.jlceda-snapshot/1";

    public static SchematicSnapshot Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("原理图快照为空。");
        using JsonDocument wendang = JsonDocument.Parse(json);
        JsonElement gen = wendang.RootElement;
        if (gen.ValueKind != JsonValueKind.Object) throw new InvalidDataException("原理图快照格式无效。");
        string jiegouMoshi = Text(gen, "schema");
        if (jiegouMoshi != Schema) throw new InvalidDataException($"不支持此原理图快照版本：{(jiegouMoshi.Length == 0 ? "未声明" : jiegouMoshi)}。");
        JsonElement laiyuan = default;
        if (Property(gen, "source", out JsonElement rawSource) && rawSource.ValueKind == JsonValueKind.Object) laiyuan = rawSource;

        List<SchematicComponent> components = ReadComponents(gen);
        List<SchematicNet> nets = gjwl(components);
        SchematicSnapshot kuaizhao = new()
        {
            ProjectId = laiyuan.ValueKind == JsonValueKind.Object ? Text(laiyuan, "projectId") : "",
            ProjectName = laiyuan.ValueKind == JsonValueKind.Object ? Text(laiyuan, "projectName") : "",
            SchematicUuid = laiyuan.ValueKind == JsonValueKind.Object ? Text(laiyuan, "schematicUuid") : "",
            ClientVersion = laiyuan.ValueKind == JsonValueKind.Object ? Text(laiyuan, "clientVersion") : "",
            CapturedAt = laiyuan.ValueKind == JsonValueKind.Object && DateTimeOffset.TryParse(Text(laiyuan, "capturedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset captured) ? captured : DateTimeOffset.MinValue,
            Components = components,
            Nets = nets
        };
        return new SchematicSnapshot
        {
            Schema = kuaizhao.Schema,
            ProjectId = kuaizhao.ProjectId,
            ProjectName = kuaizhao.ProjectName,
            SchematicUuid = kuaizhao.SchematicUuid,
            ClientVersion = kuaizhao.ClientVersion,
            CapturedAt = kuaizhao.CapturedAt,
            Components = kuaizhao.Components,
            Nets = kuaizhao.Nets,
            Hash = jshx(kuaizhao)
        };
    }

    private static List<SchematicComponent> ReadComponents(JsonElement root)
    {
        if (!Property(root, "components", out JsonElement rawComponents) || rawComponents.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("原理图快照缺少 components 数组。");
        List<SchematicComponent> components = [];
        HashSet<string> references = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement xiangmuXiang in rawComponents.EnumerateArray())
        {
            if (xiangmuXiang.ValueKind != JsonValueKind.Object) throw new InvalidDataException("原理图快照中的器件格式无效。");
            string reference = Text(xiangmuXiang, "reference");
            if (reference.Length == 0) throw new InvalidDataException("原理图快照中的器件缺少位号。");
            if (!references.Add(reference)) throw new InvalidDataException($"原理图快照中的器件位号重复：{reference}。");
            List<SchematicPin> yinjiaoJi = [];
            if (Property(xiangmuXiang, "pins", out JsonElement rawPins))
            {
                if (rawPins.ValueKind != JsonValueKind.Array) throw new InvalidDataException($"器件 {reference} 的引脚格式无效。");
                foreach (JsonElement rawPin in rawPins.EnumerateArray())
                {
                    if (rawPin.ValueKind != JsonValueKind.Object) continue;
                    string number = Text(rawPin, "number");
                    if (number.Length == 0) continue;
                    string mingcheng = Text(rawPin, "name");
                    string net = Text(rawPin, "net");
                    yinjiaoJi.Add(new(number, mingcheng.Length == 0 ? number : mingcheng, net.Length == 0 ? null : net));
                }
            }
            Dictionary<string, string> attributes = new(StringComparer.OrdinalIgnoreCase);
            if (Property(xiangmuXiang, "attributes", out JsonElement rawAttributes) && rawAttributes.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in rawAttributes.EnumerateObject())
                {
                    if (property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
                        attributes[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() ?? "" : property.Value.GetRawText();
                }
            foreach(var (jsonName,attribute) in new[]{("deviceName","DeviceName"),("value","Value"),("description","Description")})
            {
                string zhi=Text(xiangmuXiang,jsonName);
                if(!string.IsNullOrWhiteSpace(zhi)&&(!attributes.TryGetValue(attribute,out var existing)||string.IsNullOrWhiteSpace(existing)))
                    attributes[attribute]=zhi;
            }
            }
            yinjiaoJi.Sort((left, right) => ComparePinNumbers(left.Number, right.Number));
            components.Add(new(reference, Text(xiangmuXiang, "name"), NullIfEmpty(Text(xiangmuXiang, "footprint")), yinjiaoJi, attributes));
        }
        components.Sort((left, right) => CompareReferences(left.Reference, right.Reference));
        return components;
    }

    private static List<SchematicNet> gjwl(IEnumerable<SchematicComponent> components)
    {
        Dictionary<string, SortedSet<string>> jiedianJi = new(StringComparer.Ordinal);
        foreach (SchematicComponent component in components)
            foreach (SchematicPin yinjiao in component.Pins)
            {
                if (string.IsNullOrEmpty(yinjiao.Net)) continue;
                if (!jiedianJi.TryGetValue(yinjiao.Net, out SortedSet<string>? set)) jiedianJi[yinjiao.Net] = set = new(StringComparer.Ordinal);
                set.Add($"{component.Reference}.{yinjiao.Number}");
            }
        return jiedianJi.Select(pair => new SchematicNet(pair.Key, pair.Value.ToArray()))
            .OrderBy(net => net.Name, StringComparer.Ordinal).ToList();
    }

    private static string jshx(SchematicSnapshot snapshot)
    {
        StringBuilder canonical = new();
        canonical.Append("schema=").Append(snapshot.Schema).Append('\n');
        canonical.Append("project=").Append(snapshot.ProjectId).Append('\n');
        canonical.Append("schematic=").Append(snapshot.SchematicUuid).Append('\n');
        foreach (SchematicComponent component in snapshot.Components.OrderBy(c => c.Reference, StringComparer.Ordinal))
        {
            canonical.Append("C|").Append(component.Reference).Append('|').Append(component.Name).Append('|').Append(component.Footprint ?? "").Append('\n');
            foreach (var attribute in component.Attributes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                canonical.Append("A|").Append(attribute.Key).Append('|').Append(attribute.Value).Append('\n');
            foreach (SchematicPin yinjiao in component.Pins.OrderBy(p => p.Number, StringComparer.Ordinal))
                canonical.Append("P|").Append(yinjiao.Number).Append('|').Append(yinjiao.Name).Append('|').Append(yinjiao.Net ?? "").Append('\n');
        }
        foreach (SchematicNet net in snapshot.Nets.OrderBy(n => n.Name, StringComparer.Ordinal))
            canonical.Append("N|").Append(net.Name).Append('|').Append(string.Join(",", net.Nodes.OrderBy(n => n, StringComparer.Ordinal))).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()))).ToLowerInvariant();
    }

    private static bool Property(JsonElement parent, string name, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out value);
    }

    private static string Text(JsonElement parent, string name)
    {
        if (!Property(parent, name, out JsonElement zhi) || zhi.ValueKind != JsonValueKind.String) return "";
        return (zhi.GetString() ?? "").Trim();
    }

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    private static int ComparePinNumbers(string left, string right)
    {
        bool leftNumeric = int.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out int leftNumber);
        bool rightNumeric = int.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out int rightNumber);
        if (leftNumeric && rightNumeric) return leftNumber.CompareTo(rightNumber);
        if (leftNumeric != rightNumeric) return leftNumeric ? -1 : 1;
        return StringComparer.OrdinalIgnoreCase.Compare(left, right);
    }

    private static int CompareReferences(string left, string right) => StringComparer.OrdinalIgnoreCase.Compare(left, right);
}
