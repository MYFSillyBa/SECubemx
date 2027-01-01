using System.Globalization;
using System.Text.Json;

namespace ESP32CubeMX.Core;

// HAL2 clocks are NOT HAL1 RCC register fields. The DFP graph is imported
// independently, using its real coordinates, topology and declared values.
// ComputedHz means the arithmetic implied by the descriptor's default controls;
// it is not a verified running clock or permission to modify a project.
public sealed record Stm32Hal2ClockChoice(string Token, decimal? Number, string Label, bool Removed);
public sealed record Stm32Hal2ClockInput(string Id, string From, string Label, string Description, bool? Available);
public sealed record Stm32Hal2ClockAction(string Type, string Condition, string Message, IReadOnlyList<Stm32Hal2ClockChoice> Choices);
public sealed record Stm32Hal2ClockEdge(string From, string To, string InputId, bool? DefaultSelected, bool InOutputTargets, bool InMuxInputs);
public sealed record Stm32Hal2ClockRoutingPoint(double X, double Y, int? Index, string Kind);
public sealed record Stm32Hal2ClockTransition(string Id, string SourceTaskId, string TargetTaskId, IReadOnlyList<Stm32Hal2ClockRoutingPoint> Points);
public sealed record Stm32Hal2ClockEvidence(decimal DeclaredHz,decimal DefaultRouteHz,decimal? RecordedRouteHz,string DefaultRoute,string? RecordedRoute)
{
    public string Status => RecordedRouteHz is not {} f ? "RecordedRouteUnavailable" :
        Math.Abs(f-DeclaredHz)<=1m ? "RecordedRouteMatchesDeclaration" : "NeitherRouteMatchesDeclaration";
}
public sealed record Stm32Hal2ClockDiagnostic(string NodeId, string Code, string Message)
{
    public Stm32Hal2ClockEvidence? Evidence {get;init;}
}

public sealed record Stm32Hal2ClockNode(
    string Id, string Kind, string Label, string Description, string Role, string Block,
    string OutputClockId, string Unit, string UnitFactor,
    double X, double Y, double Width, double Height,
    string RawDefault, string RawValue, string Orientation,
    decimal? DeclaredHz, decimal? RecordedHz, decimal? ComputedHz, decimal? Fraction,
    decimal? Minimum, decimal? Maximum,
    IReadOnlyList<string> OutputTargets, IReadOnlyList<Stm32Hal2ClockInput> MuxInputs,
    IReadOnlyList<Stm32Hal2ClockChoice> Choices, IReadOnlyList<Stm32Hal2ClockAction> Actions,
    IReadOnlyList<string> ClockedInstances, IReadOnlyList<string> FractionTargets,
    decimal? FractionDivisor, bool TrustZoneResource, bool RequiresContext,
    bool IsDecoration, string OrphanLabel)
{
    public bool CanEdit => false;
    public bool IsFrequencyOutput => Kind == "editableValue";
    public bool? NominalWithinBounds => Kind=="fractionalValue" || IsDecoration || ComputedHz is not {} f || (Minimum is null && Maximum is null) ? null : (Minimum is null || f >= Minimum) && (Maximum is null || f <= Maximum);
    public bool? MatchesDeclaredFrequency => DeclaredHz.HasValue && ComputedHz.HasValue
        ? Math.Abs(DeclaredHz.Value - ComputedHz.Value) <= 1m : null;
}

public sealed record Stm32Hal2ClockSnapshot(
    string TreeId, string SchemaVersion, string MasterVersion, string Version, string Copyright,
    IReadOnlyList<Stm32Hal2ClockNode> Nodes, IReadOnlyList<Stm32Hal2ClockEdge> Edges,
    IReadOnlyList<Stm32Hal2ClockTransition> Transitions, IReadOnlyList<Stm32Hal2ClockDiagnostic> Diagnostics)
{
    public bool CanEdit => false; // no unproved HAL2 source/voltage/constraint/IOC writes
    public string? SourceFile { get; init; } // source identity for diagnostics; never copied into the project
}

public static class Stm32Hal2Clock
{
    private static readonly StringComparer Ids = StringComparer.Ordinal;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static Stm32Hal2ClockSnapshot Load(string path)
    {
        using var shujuliu = File.OpenRead(path);
        using var wendang = JsonDocument.Parse(shujuliu, new JsonDocumentOptions { MaxDepth = 96 });
        return Parse(wendang.RootElement) with { SourceFile = Path.GetFullPath(path) };
    }

    public static Stm32Hal2ClockSnapshot Parse(JsonElement root)
    {
        var shu = Field(root, "tree");
        var yuansuJi = Field(shu, "elements");
        if (yuansuJi.ValueKind != JsonValueKind.Array) throw new InvalidDataException("HAL2 clock descriptor has no tree.elements array.");
        var banben = String(shu, "schema_version");
        if (!banben.StartsWith("1.", StringComparison.Ordinal)) throw new InvalidDataException("Unsupported HAL2 clock schema: " + banben);
        var shuomingJi = new List<Stm32Hal2ClockDiagnostic>();
        void Note(string id, string code, string text) => shuomingJi.Add(new(id, code, text));
        var jiedianJi = new Dictionary<string, Stm32Hal2ClockNode>(Ids);
        foreach (var xiangmuXiang in yuansuJi.EnumerateArray())
        {
            var biaoshi = String(xiangmuXiang, "id");
            var leibie = String(xiangmuXiang, "type");
            if (biaoshi.Length == 0 || leibie.Length == 0) throw new InvalidDataException("HAL2 clock node is missing id/type.");
            if (jiedianJi.ContainsKey(biaoshi)) throw new InvalidDataException("Duplicate HAL2 clock node: " + biaoshi);
            var label = String(Field(xiangmuXiang, "label"), "text");
            var weizhi = Field(xiangmuXiang, "position");
            var daxiao = Field(xiangmuXiang, "size");
            var danwei = Field(xiangmuXiang, "unit");
            var rawDef = String(xiangmuXiang, "default");
            var rawVal = String(xiangmuXiang, "value");
            var freq = leibie is "fixedSource" or "variableSource" or "distinctFrequencieOscillator" or "editableValue";
            var decoration = leibie == "RectangularShape";
            var caozuoJi = Items(xiangmuXiang, "actions").Select(a => new Stm32Hal2ClockAction(
                String(a, "type"), String(a, "condition"), String(a, "message"), Choices(a))).ToArray();
            var shuruJi = Items(xiangmuXiang, "possible_Input").Select(i => new Stm32Hal2ClockInput(
                String(i, "input_Id"), String(i, "from"), String(i, "label"), String(i, "description"), Bool(i, "available"))).ToArray();
            var tz = Bool(xiangmuXiang, "isTrustZone") == true;
            var chushu = Field(xiangmuXiang, "fracDivisor");
            decimal? fenmu = Power(Num(Field(chushu, "base")), Num(Field(chushu, "power")));
            bool context = caozuoJi.Length != 0 || tz || leibie == "distinctFrequencieOscillator";
            var node = new Stm32Hal2ClockNode(biaoshi, leibie, label, String(xiangmuXiang, "description"), String(xiangmuXiang, "role"), String(xiangmuXiang, "block"),
                String(xiangmuXiang, "outputClockId"), String(danwei, "text"), String(danwei, "factor"),
                Coordinate(weizhi, "x"), Coordinate(weizhi, "y"), Coordinate(daxiao, "width"), Coordinate(daxiao, "height"),
                rawDef, rawVal, String(xiangmuXiang, "orientation"),
                freq ? Num(Field(xiangmuXiang, "default")) : null, freq ? Num(Field(xiangmuXiang, "value")) : null, null, null,
                Num(Field(xiangmuXiang, "min")), Num(Field(xiangmuXiang, "max")), Strings(xiangmuXiang, "outputTargets"), shuruJi,
                Choices(xiangmuXiang), caozuoJi, Strings(xiangmuXiang, "clocked_instance"), Strings(xiangmuXiang, "multiplicatorFactor"),
                fenmu, tz, context, decoration, String(Field(xiangmuXiang, "orphanLink"), "label"));
            jiedianJi.Add(biaoshi, node);
            if (!decoration && leibie != "multiplexor" && rawDef != rawVal &&
                !(Number(rawDef) is {} d && Number(rawVal) is {} v && d == v))
                Note(biaoshi, "DefaultValueConflict", "Descriptor default and recorded control value differ; nominal evaluation uses default only.");
        }

        // outputTargets are the electrical graph; transitions are artwork and may
        // deliberately omit orphan-labelled wires. Mux possible_Input carries
        // its exact selector token (numeric value is an unrelated/stale index).
        var upstream = jiedianJi.Keys.ToDictionary(id => id, _ => new HashSet<string>(Ids), Ids);
        foreach (var node in jiedianJi.Values)
        foreach (var mubiao in node.OutputTargets)
        {
            if (upstream.TryGetValue(mubiao, out var incoming)) incoming.Add(node.Id);
            else Note(node.Id, "MissingOutputTarget", "Unknown output target: " + mubiao);
        }
        var edges = new List<Stm32Hal2ClockEdge>();
        foreach (var node in jiedianJi.Values)
        {
            var incoming = upstream[node.Id];
            if (node.Kind == "multiplexor")
            {
                foreach (var shuru in node.MuxInputs)
                {
                    var paired = incoming.Contains(shuru.From);
                    if (!paired || !jiedianJi.ContainsKey(shuru.From))
                        Note(node.Id, "UnpairedMuxInput", "Mux input lacks matching source outputTargets: " + shuru.Id + " <- " + shuru.From);
                    edges.Add(new(shuru.From, node.Id, shuru.Id, Ids.Equals(shuru.Id, node.RawDefault), paired, true));
                }
                foreach (var from in incoming.Where(from => !node.MuxInputs.Any(i => Ids.Equals(i.From, from))))
                {
                    Note(node.Id, "UnpairedMuxTarget", "Source outputTargets has no corresponding mux input: " + from);
                    edges.Add(new(from, node.Id, "", null, true, false));
                }
            }
            else
                foreach (var from in incoming) edges.Add(new(from, node.Id, "", null, true, false));
        }

        var primaryMemo = new Dictionary<string, (decimal? Hz, decimal? Fraction, bool RequiresContext)>(Ids);
        var primaryVisiting = new HashSet<string>(Ids);
        var secondaryMemo = new Dictionary<string, (decimal? Hz,decimal? Fraction,bool RequiresContext)>(Ids);
        var secondaryVisiting = new HashSet<string>(Ids);
        Stm32Hal2ClockInput? Selected(Stm32Hal2ClockNode node,bool recorded)
        {
            string lingpai=recorded?node.RawValue:node.RawDefault;
            var pipeiJieguo=node.MuxInputs.Where(i=>Ids.Equals(i.Id,lingpai)).Take(2).ToArray();
            if(pipeiJieguo.Length==1)return pipeiJieguo[0];
            if(!recorded||pipeiJieguo.Length!=0||!int.TryParse(lingpai,NumberStyles.None,Invariant,out int index)||index<0||index>=node.MuxInputs.Count)return null;
            return node.MuxInputs[index]; // diagnostic replay only, never a real register setting
        }
        (decimal? Hz, decimal? Fraction, bool RequiresContext) Eval(string id,bool recorded=false)
        {
            var memo=recorded?secondaryMemo:primaryMemo;
            var visiting=recorded?secondaryVisiting:primaryVisiting;
            void Mark(string id,string code,string text){if(!recorded) Note(id,code,text);}
            if (memo.TryGetValue(id, out var hit)) return hit;
            if (!jiedianJi.TryGetValue(id, out var node)) return (null, null, true);
            if (!visiting.Add(id)) { Mark(id, "Cycle", "Default-selected graph contains a cycle."); return (null, null, true); }
            decimal? hz = null, fraction = null;
            bool context = node.RequiresContext || shuomingJi.Any(n => n.NodeId == id && n.Code == "DefaultValueConflict");
            var yuanshiZhi = Number(recorded?node.RawValue:node.RawDefault);
            var parents = upstream[id];
            bool ValidChoice(decimal x) => node.Choices.Count == 0 ||
                node.Choices.Any(c => !c.Removed && c.Number == x);
            decimal? Single(IEnumerable<string> sources)
            {
                var liebiao = sources.Distinct(Ids).ToArray();
                if (liebiao.Length != 1) return null;
                var data = Eval(liebiao[0],recorded);
                context |= data.RequiresContext;
                return data.Hz;
            }

            try
            {
                switch (node.Kind)
                {
                    case "RectangularShape":
                        break;
                    case "fixedSource": case "variableSource": case "distinctFrequencieOscillator":
                        if (yuanshiZhi is > 0 && ValidChoice(yuanshiZhi.Value) && parents.Count == 0) hz = yuanshiZhi;
                        break;
                    case "multiplexor":
                    {
                        var yiXuanxiang = Selected(node,recorded);
                        if (yiXuanxiang != null && parents.Contains(yiXuanxiang.From))
                        {
                            // "available" is configured at runtime; retain the original
                            // flag but never interpret a false placeholder as a clock value.
                            context |= yiXuanxiang.Available.HasValue;
                            hz = Single([yiXuanxiang.From]);
                        }
                        else Mark(id, "UnresolvedMuxDefault", "No unique, connected input matching the declared default token.");
                        break;
                    }
                    case "divider":
                        if (yuanshiZhi is > 0 && ValidChoice(yuanshiZhi.Value) && Single(parents) is {} divInput) hz = divInput / yuanshiZhi.Value;
                        break;
                    case "fractionalValue":
                        // HAL2 DFPs put FRACN inline between M and N; the
                        // upstream Hz is carried unchanged while the fractional
                        // numerator is supplied separately to the bound N.
                        // A standalone numerator (no input) is also unambiguous.
                        if (parents.Count <= 1 && yuanshiZhi is >= 0 && node.FractionDivisor is > 0 &&
                            yuanshiZhi < node.FractionDivisor && (node.Minimum is null || yuanshiZhi >= node.Minimum) &&
                            (node.Maximum is null || yuanshiZhi <= node.Maximum))
                        {
                            fraction = yuanshiZhi.Value / node.FractionDivisor.Value;
                            if (parents.Count == 1) hz = Single(parents);
                        }
                        break;
                    case "multiplier":
                    {
                        var fractional = parents.Where(x => jiedianJi[x].Kind == "fractionalValue").ToArray();
                        var realParents = parents.Except(fractional, Ids).ToArray();
                        if (yuanshiZhi is > 0 && ValidChoice(yuanshiZhi.Value) && fractional.Length <= 1)
                        {
                            decimal? correction = 0, laiyuan = null;
                            if (fractional.Length == 1)
                            {
                                var fn = jiedianJi[fractional[0]];
                                var f = Eval(fn.Id,recorded);
                                context |= f.RequiresContext;
                                correction = fn.FractionTargets.Count == 1 && Ids.Equals(fn.FractionTargets[0], id) ? f.Fraction : null;
                                if (realParents.Length == 0 && upstream[fn.Id].Count == 1) laiyuan = f.Hz;
                                else if (realParents.Length == 1 && upstream[fn.Id].Count == 0) laiyuan = Single(realParents);
                                // Multiple independent frequency inputs are ambiguous.
                            }
                            else laiyuan = Single(realParents);
                            if (laiyuan.HasValue && correction.HasValue) hz = laiyuan.Value * (yuanshiZhi.Value + correction.Value);
                        }
                        break;
                    }
                    case "editableValue":
                        hz = Single(parents);
                        break;
                    default:
                        Mark(id, "UnsupportedNodeType", "Unknown HAL2 clock node kind: " + node.Kind);
                        context = true;
                        break;
                }
            }
            catch (OverflowException) { Mark(id, "NumericOverflow", "Default frequency arithmetic exceeded decimal range."); }
            finally { visiting.Remove(id); }

            if (!node.IsDecoration && node.Kind != "fractionalValue" && !hz.HasValue)
                Mark(id, "UnresolvedFrequency", "Default frequency is not derivable from the supplied graph.");
            if (node.Kind == "fractionalValue" && !fraction.HasValue)
                Mark(id, "UnresolvedFraction", "Fractional numerator/divisor or binding is not verified.");
            if (node.Kind != "fractionalValue" && hz is {} h && ((node.Minimum is {} zuixiaoZhi && h < zuixiaoZhi) || (node.Maximum is {} zuidaZhi && h > zuidaZhi)))
            {
                Mark(id, "DeclaredLimitConflict", "Nominal calculation is outside the descriptor's numeric bounds.");
                context = true;
            }
            if (hz is {} computed && node.DeclaredHz is {} yishengmingXiang && Math.Abs(computed - yishengmingXiang) > 1m)
            {
                Mark(id, "DeclaredFrequencyConflict", "Nominal calculation differs from the descriptor's declared frequency.");
                context = true;
            }
            return memo[id] = (hz, fraction, context);
        }

        // Iterate the stable original insertion order; do not mutate nodes while
        // calculating. Every result is independent of any saved derived field.
        var jieguoJi = new List<Stm32Hal2ClockNode>(jiedianJi.Count);
        foreach (var node in jiedianJi.Values)
        {
            var data = Eval(node.Id);
            jieguoJi.Add(node with { ComputedHz = data.Hz, Fraction = data.Fraction, RequiresContext = data.RequiresContext });
        }
        // Explain a mismatch without converting an output placeholder into an input.
        // Both runs use the same arithmetic, but independent controls/caches. "value" may
        // be a mux index while "default" is a symbolic token; neither proves a running board.
        string Route(string id,bool recorded)
        {
            var trail=new List<string>();var yijianXiang=new HashSet<string>(Ids);
            while(jiedianJi.TryGetValue(id,out var node)&&yijianXiang.Add(id)&&trail.Count<28){
                string kongjian=recorded?node.RawValue:node.RawDefault;
                string label=node.Kind switch{"divider"=>id+" ÷"+kongjian,"multiplier"=>id+" ×"+kongjian,
                    "fractionalValue"=>id+" FRAC="+kongjian,"fixedSource" or "variableSource" or "distinctFrequencieOscillator"=>id+" "+kongjian+" Hz",_=>id};
                trail.Add(label);
                if(node.Kind=="multiplexor"){var mux=Selected(node,recorded);if(mux is null||!upstream[id].Contains(mux.From))break;id=mux.From;continue;}
                var parents=upstream[id];if(parents.Count==0)break;
                if(node.Kind=="multiplier"&&parents.Count==2){
                    var zhuti=parents.Where(key=>jiedianJi[key].Kind!="fractionalValue").ToArray();
                    var fractions=parents.Where(key=>jiedianJi[key].Kind=="fractionalValue").ToArray();
                    if(zhuti.Length==1&&fractions.Length==1){
                        var bujian=jiedianJi[fractions[0]];
                        trail[^1]+=" (+"+(recorded?bujian.RawValue:bujian.RawDefault)+"/"+bujian.FractionDivisor?.ToString(Invariant)+")";
                        id=zhuti[0];continue;
                    }
                }
                if(parents.Count!=1){trail.Add("("+string.Join(" + ",parents.Order(StringComparer.Ordinal).Take(4))+")");break;}
                id=parents.Single();
            }
            trail.Reverse();return string.Join(" → ",trail);
        }
        for(int index=0;index<shuomingJi.Count;index++){
            var d=shuomingJi[index];
            if(d.Code!="DeclaredFrequencyConflict"||jiedianJi[d.NodeId].DeclaredHz is not {} declaration
                ||Eval(d.NodeId).Hz is not {} nominal)continue;
            var alternative=Eval(d.NodeId,true).Hz;
            shuomingJi[index]=d with {Evidence=new(declaration,nominal,alternative,Route(d.NodeId,false),
                alternative.HasValue?Route(d.NodeId,true):null)};
        }
        var transitions = Items(shu, "transitions").Select(t => new Stm32Hal2ClockTransition(
            String(t, "id"), String(t, "sourceTaskId"), String(t, "targetTaskId"),
            Items(t, "transitionRoutingPoint").Select(p => new Stm32Hal2ClockRoutingPoint(
                Coordinate(p, "x"), Coordinate(p, "y"), Integer(p, "pointIndex"), String(p, "kind"))).ToArray())).ToArray();

        return new(String(shu, "id"), banben, String(root, "master_clock_version"), String(root, "version"), String(root, "copyright"),
            jieguoJi.AsReadOnly(), edges.AsReadOnly(), transitions, shuomingJi.AsReadOnly());
    }

    private static JsonElement Field(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var zhi) ? zhi : default;
    private static IEnumerable<JsonElement> Items(JsonElement e, string key) =>
        Field(e, key) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().ToArray() : [];
    private static string Token(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => e.GetRawText(),
        _ => ""
    };
    private static string String(JsonElement e, string key) => Token(Field(e, key));
    private static string[] Strings(JsonElement e, string key) => Items(e, key).Select(Token).Where(x => x.Length != 0).ToArray();
    private static decimal? Number(string s) => decimal.TryParse(s, NumberStyles.Float, Invariant, out var x) ? x : null;
    private static decimal? Num(JsonElement e) => Number(Token(e));
    private static bool? Bool(JsonElement e, string key) => Field(e, key).ValueKind switch
    {
        JsonValueKind.True => true, JsonValueKind.False => false, _ => null
    };
    private static Stm32Hal2ClockChoice[] Choices(JsonElement e) => Items(e, "oneOf").Select(c =>
        new Stm32Hal2ClockChoice(String(c, "const"), Num(Field(c, "const")), String(c, "titre"), Bool(c, "isRemoved") == true)).ToArray();
    private static double Coordinate(JsonElement e, string key) =>
        double.TryParse(String(e, key), NumberStyles.Float, Invariant, out var d) && double.IsFinite(d) ? d : 0;
    private static int? Integer(JsonElement e, string key) => int.TryParse(String(e, key), NumberStyles.Integer, Invariant, out int n) ? n : null;
    private static decimal? Power(decimal? b, decimal? p)
    {
        if (b is not (> 0 and <= 16) || p is not (>= 0 and <= 32) || decimal.Truncate(p.Value) != p.Value) return null;
        try { decimal zhi = 1; for (int xunhuanSuoyin = 0; xunhuanSuoyin < (int)p.Value; xunhuanSuoyin++) zhi *= b.Value; return zhi; }
        catch (OverflowException) { return null; }
    }
}