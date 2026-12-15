// FoilLabShaderGraphPatch.cs: the text side of FoilLabHdrpWaterGraph. Rewires a copy of HDRP's default Water.shadergraph so its
// waves come from FoilLabSeaWaterSG.hlsl, with no hand wiring in Shader Graph. Plain C# (no UnityEditor), so it can be tested
// outside Unity.
//
// A .shadergraph file is "multi-JSON": JSON objects separated by a blank line; the first is the graph (m_Nodes, m_Edges), the rest
// are its nodes and slots, each with an m_ObjectId. The patch:
//   vertex:   a Custom Function "FoilLabSeaDisplacement" (PositionOS from a Position node in object space, which is what HDRP's
//             own node reads when its input is left empty) takes over every edge that left Evaluate Simulation Displacement's
//             Displacement (slot 1) and LowFrequencyHeight (slot 2);
//   fragment: UV0 and UV1 nodes feed a Custom Function "FoilLabSeaNormal", which takes over every edge that left Evaluate
//             Simulation Additional Data's normals and deep foam, and Evaluate Foam Data's surface foam and smoothness.
// HDRP's own nodes stay in the graph, unconnected on those outputs (Shader Graph does not generate them).
// Slot ids are HDRP 17.3's (EvaluateDisplacement_Water.cs, EvaluateSimulationAdditionalData_Water.cs). Checked against the real
// HDRP 17.3 Water.shadergraph (Runtime/RenderPipelineResources/ShaderGraph), which has no Compute/Pack Vertex Data nodes:
// the water target packs uv0/uv1 itself (Vertex.template.hlsl PackWaterVertexData).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FoilLab
{
    public static class FoilLabShaderGraphPatch
    {
        /// <summary>Written into the displacement node's (unused) body: a graph that carries it is up to date.</summary>
        public const string Version = "FoilLab FLSG-v3";
        public const string DisplacementFunction = "FoilLabSeaDisplacement", NormalFunction = "FoilLabSeaNormal";

        const string TypeCustomFunction = "UnityEditor.ShaderGraph.CustomFunctionNode";
        const string TypeUV = "UnityEditor.ShaderGraph.UVNode";
        const string TypePosition = "UnityEditor.ShaderGraph.PositionNode";
        const string TypeV1 = "UnityEditor.ShaderGraph.Vector1MaterialSlot";
        const string TypeV3 = "UnityEditor.ShaderGraph.Vector3MaterialSlot";
        const string TypeV4 = "UnityEditor.ShaderGraph.Vector4MaterialSlot";

        /// <summary>Patch the Water.shadergraph text. hlslGuid: the asset GUID of FoilLabSeaWaterSG.hlsl. Throws with a readable
        /// reason if the graph does not have the nodes the patch needs.</summary>
        public static string Patch(string graphText, string hlslGuid, out string report)
        {
            var objs = new List<SgJObj>();
            foreach (var part in graphText.Replace("\r\n", "\n").Split(new[] { "\n\n" }, StringSplitOptions.None))
            {
                if (part.Trim().Length == 0) continue;
                objs.Add((SgJObj)SgJson.Parse(part));
            }
            if (objs.Count < 2) throw new InvalidOperationException("not a Shader Graph file (no node objects)");
            var graph = objs[0];
            var nodes = graph.Arr("m_Nodes");
            var edges = graph.Arr("m_Edges");
            if (nodes == null || edges == null) throw new InvalidOperationException("the first object has no m_Nodes / m_Edges");
            foreach (var o in objs)
                if (o.Str("m_Type") == TypeCustomFunction && (o.Str("m_FunctionName") == DisplacementFunction || o.Str("m_FunctionName") == NormalFunction))
                    throw new InvalidOperationException("this graph is already patched (copy HDRP's Water.shadergraph again)");

            var disp = FindAll(objs, "EvaluateDisplacement_Water");
            var addl = FindAll(objs, "EvaluateSimulationAdditionalData_Water");
            var foam = FindAll(objs, "EvaluateFoamData_Water");
            if (disp.Count == 0) throw new InvalidOperationException("no Evaluate Simulation Displacement node");
            if (addl.Count == 0) throw new InvalidOperationException("no Evaluate Simulation Additional Data node");

            string idDisp = NewId(1), idNorm = NewId(2), idUv0 = NewId(3), idUv1 = NewId(4), idPos = NewId(5);
            var dispIds = new HashSet<string>(); foreach (var n in disp) dispIds.Add(n.Str("m_ObjectId"));
            var addlIds = new HashSet<string>(); foreach (var n in addl) addlIds.Add(n.Str("m_ObjectId"));

            var foamIds = new HashSet<string>(); foreach (var n in foam) foamIds.Add(n.Str("m_ObjectId"));

            int nDisp = 0, nNorm = 0, nFoam = 0;
            foreach (var e in edges.Items)
            {
                var outSlot = ((SgJObj)e).Obj("m_OutputSlot");
                var outNode = outSlot.Obj("m_Node");
                string id = outNode.Str("m_Id");
                int slot = outSlot.Int("m_SlotId");
                if (dispIds.Contains(id) && (slot == 1 || slot == 2))
                {   // Displacement -> 1, LowFrequencyHeight -> 2 (the same ids on the new node)
                    outNode.Set("m_Id", SgJson.Str(idDisp)); outSlot.Set("m_SlotId", SgJson.Num(slot)); nDisp++;
                }
                else if (addlIds.Contains(id) && (slot == 1 || slot == 2))
                {   // NormalWS -> 2, LowFrequencyNormalWS -> 3
                    outNode.Set("m_Id", SgJson.Str(idNorm)); outSlot.Set("m_SlotId", SgJson.Num(slot + 1)); nNorm++;
                }
                else if (addlIds.Contains(id) && slot == 3)
                {   // DeepFoam feeds the native scattering node.
                    outNode.Set("m_Id", SgJson.Str(idNorm)); outSlot.Set("m_SlotId", SgJson.Num(6)); nFoam++;
                }
                else if (foamIds.Contains(id) && (slot == 2 || slot == 3))
                {   // Surface foam and the corresponding smoothness feed the material.
                    outNode.Set("m_Id", SgJson.Str(idNorm)); outSlot.Set("m_SlotId", SgJson.Num(slot + 2)); nFoam++;
                }
            }
            if (nDisp == 0) throw new InvalidOperationException("Evaluate Simulation Displacement's Displacement / LowFrequencyHeight feed nothing (HDRP changed the graph?)");
            if (nNorm == 0) throw new InvalidOperationException("Evaluate Simulation Additional Data's normals feed nothing (HDRP changed the graph?)");

            if (nFoam != 3) throw new InvalidOperationException("HDRP water must feed one deep foam, one surface foam and one foam smoothness edge");

            edges.Items.Add(Edge(idPos, 0, idDisp, 0));   // PositionOS
            edges.Items.Add(Edge(idUv0, 0, idNorm, 0));   // UV0
            edges.Items.Add(Edge(idUv1, 0, idNorm, 1));   // UV1

            double dx = Pos(disp[0], "x") + 0, dy = Pos(disp[0], "y") + 260;
            double nx = Pos(addl[0], "x") + 0, ny = Pos(addl[0], "y") + 300;
            var add = new List<SgJObj>();
            add.Add(CustomFunction(idDisp, "FoilLab Sea Displacement (Custom Function)", DisplacementFunction, hlslGuid,
                Version + ": SeaField / SpectralOcean waves + wake + bow ridge (FoilLabHdrpWaterGraph)", dx, dy,
                new[] { Slot(NewId(11), TypeV3, 0, "PositionOS", 0), Slot(NewId(12), TypeV3, 1, "Displacement", 1), Slot(NewId(13), TypeV1, 2, "LowFrequencyHeight", 1) }, add));
            add.Add(CustomFunction(idNorm, "FoilLab Sea Normal (Custom Function)", NormalFunction, hlslGuid,
                Version + ": sea normals, bow and wake relief, foam and entrained air (FoilLabHdrpWaterGraph)", nx, ny,
                new[] { Slot(NewId(21), TypeV4, 0, "UV0", 0), Slot(NewId(22), TypeV4, 1, "UV1", 0), Slot(NewId(23), TypeV3, 2, "NormalWS", 1), Slot(NewId(24), TypeV3, 3, "LowFrequencyNormalWS", 1),
                    Slot(NewId(25), TypeV1, 4, "Foam", 1), Slot(NewId(26), TypeV1, 5, "Smoothness", 1), Slot(NewId(27), TypeV1, 6, "DeepFoam", 1) }, add));
            add.Add(PositionNode(idPos, NewId(33), dx - 220, dy, add));
            add.Add(UvNode(idUv0, 0, NewId(31), nx - 260, ny, add));
            add.Add(UvNode(idUv1, 1, NewId(32), nx - 260, ny + 150, add));
            foreach (var o in add)
                if (o.Str("m_Type") == TypeCustomFunction || o.Str("m_Type") == TypeUV || o.Str("m_Type") == TypePosition) nodes.Items.Add(new SgJObj().Set("m_Id", SgJson.Str(o.Str("m_ObjectId"))));

            var sb = new StringBuilder();
            foreach (var o in objs) { SgJson.Write(o, sb, 0); sb.Append("\n\n"); }
            foreach (var o in add) { SgJson.Write(o, sb, 0); sb.Append("\n\n"); }
            report = $"rewired {nDisp} displacement, {nNorm} normal and {nFoam} foam edges (from {disp.Count} + {addl.Count} HDRP nodes); added 2 custom functions, 2 UV nodes and a Position node";
            return sb.ToString().TrimEnd('\n') + "\n";
        }

        /// <summary>True if the text is a graph this patch made (any version).</summary>
        public static bool IsPatched(string graphText) => graphText != null && graphText.Contains("\"" + DisplacementFunction + "\"");
        public static bool IsCurrent(string graphText) => graphText != null && graphText.Contains(Version + ":");

        // ---- graph pieces ------------------------------------------------------------------------------------------------
        static string NewId(int n) => "f01a5ea0" + n.ToString("x24", CultureInfo.InvariantCulture);

        static SgJObj Find(List<SgJObj> objs, string typeSuffix) { var l = FindAll(objs, typeSuffix); return l.Count > 0 ? l[0] : null; }
        static List<SgJObj> FindAll(List<SgJObj> objs, string typeSuffix)
        {
            var r = new List<SgJObj>();
            foreach (var o in objs) { var t = o.Str("m_Type"); if (t != null && (t == typeSuffix || t.EndsWith("." + typeSuffix, StringComparison.Ordinal))) r.Add(o); }
            return r;
        }

        static double Pos(SgJObj node, string k)
        {
            var p = node.Obj("m_DrawState")?.Obj("m_Position");
            return p != null && p.Get(k) is SgJRaw r && double.TryParse(r.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        }

        static SgJObj Edge(string outNode, int outSlot, string inNode, int inSlot) => new SgJObj()
            .Set("m_OutputSlot", new SgJObj().Set("m_Node", new SgJObj().Set("m_Id", SgJson.Str(outNode))).Set("m_SlotId", SgJson.Num(outSlot)))
            .Set("m_InputSlot", new SgJObj().Set("m_Node", new SgJObj().Set("m_Id", SgJson.Str(inNode))).Set("m_SlotId", SgJson.Num(inSlot)));

        static SgJObj NodeHead(string type, int version, string id, string name, double x, double y, double w, double h, IEnumerable<SgJObj> slots)
        {
            var slotRefs = new SgJArr();
            foreach (var s in slots) slotRefs.Items.Add(new SgJObj().Set("m_Id", SgJson.Str(s.Str("m_ObjectId"))));
            return new SgJObj()
                .Set("m_SGVersion", SgJson.Num(version))
                .Set("m_Type", SgJson.Str(type))
                .Set("m_ObjectId", SgJson.Str(id))
                .Set("m_Group", new SgJObj().Set("m_Id", SgJson.Str("")))
                .Set("m_Name", SgJson.Str(name))
                .Set("m_DrawState", new SgJObj().Set("m_Expanded", SgJson.Lit("true")).Set("m_Position", new SgJObj()
                    .Set("serializedVersion", SgJson.Str("2")).Set("x", SgJson.Num(x)).Set("y", SgJson.Num(y)).Set("width", SgJson.Num(w)).Set("height", SgJson.Num(h))))
                .Set("m_Slots", slotRefs)
                .Set("synonyms", new SgJArr())
                .Set("m_Precision", SgJson.Num(0))
                .Set("m_PreviewExpanded", SgJson.Lit("false"))
                .Set("m_DismissedVersion", SgJson.Num(0))
                .Set("m_PreviewMode", SgJson.Num(0))
                .Set("m_CustomColors", new SgJObj().Set("m_SerializableColors", new SgJArr()));
        }

        static SgJObj CustomFunction(string id, string name, string function, string hlslGuid, string body, double x, double y, SgJObj[] slots, List<SgJObj> sink)
        {
            sink.AddRange(slots);
            return NodeHead(TypeCustomFunction, 1, id, name, x, y, 260, 120, slots)
                .Set("m_SourceType", SgJson.Num(0))           // File
                .Set("m_FunctionName", SgJson.Str(function))  // the HLSL is function + "_float"
                .Set("m_FunctionSource", SgJson.Str(hlslGuid))
                .Set("m_FunctionSourceUsePragmas", SgJson.Lit("true"))
                .Set("m_FunctionBody", SgJson.Str(body));
        }

        static SgJObj UvNode(string id, int channel, string slotId, double x, double y, List<SgJObj> sink)
        {
            var outSlot = Slot(slotId, TypeV4, 0, "Out", 1);
            sink.Add(outSlot);
            return NodeHead(TypeUV, 0, id, "UV", x, y, 145, 130, new[] { outSlot }).Set("m_OutputChannel", SgJson.Num(channel));
        }

        /// <summary>Position node, Object space, default source: the vertex position HDRP's water mesh gives the graph.</summary>
        static SgJObj PositionNode(string id, string slotId, double x, double y, List<SgJObj> sink)
        {
            var outSlot = Slot(slotId, TypeV3, 0, "Out", 1);
            sink.Add(outSlot);
            return NodeHead(TypePosition, 1, id, "Position", x, y, 206, 130, new[] { outSlot })
                .Set("m_Space", SgJson.Num(0)).Set("m_PositionSource", SgJson.Num(0));
        }

        // slotType 0 = input, 1 = output; stage capability 3 = vertex and fragment
        static SgJObj Slot(string id, string type, int slotId, string name, int slotType)
        {
            var o = new SgJObj()
                .Set("m_SGVersion", SgJson.Num(0))
                .Set("m_Type", SgJson.Str(type))
                .Set("m_ObjectId", SgJson.Str(id))
                .Set("m_Id", SgJson.Num(slotId))
                .Set("m_DisplayName", SgJson.Str(name))
                .Set("m_SlotType", SgJson.Num(slotType))
                .Set("m_Hidden", SgJson.Lit("false"))
                .Set("m_ShaderOutputName", SgJson.Str(name))
                .Set("m_StageCapability", SgJson.Num(3));
            if (type == TypeV1)
                return o.Set("m_Value", SgJson.Lit("0.0")).Set("m_DefaultValue", SgJson.Lit("0.0")).Set("m_Labels", new SgJArr());
            var v = new SgJObj().Set("x", SgJson.Lit("0.0")).Set("y", SgJson.Lit("0.0")).Set("z", SgJson.Lit("0.0"));
            var d = new SgJObj().Set("x", SgJson.Lit("0.0")).Set("y", SgJson.Lit("0.0")).Set("z", SgJson.Lit("0.0"));
            if (type == TypeV4) { v.Set("w", SgJson.Lit("0.0")); d.Set("w", SgJson.Lit("0.0")); }
            return o.Set("m_Value", v).Set("m_DefaultValue", d).Set("m_Labels", new SgJArr());
        }
    }

    // ---- a small JSON tree that writes back what it read (numbers and strings keep their original text) ----------------------
    internal abstract class SgJVal { }
    internal sealed class SgJRaw : SgJVal { public readonly string Text; public SgJRaw(string t) { Text = t; } }
    internal sealed class SgJArr : SgJVal { public readonly List<SgJVal> Items = new List<SgJVal>(); }
    internal sealed class SgJObj : SgJVal
    {
        public readonly List<KeyValuePair<string, SgJVal>> Fields = new List<KeyValuePair<string, SgJVal>>();
        public SgJVal Get(string k) { foreach (var f in Fields) if (f.Key == k) return f.Value; return null; }
        public SgJObj Set(string k, SgJVal v)
        {
            for (int i = 0; i < Fields.Count; i++) if (Fields[i].Key == k) { Fields[i] = new KeyValuePair<string, SgJVal>(k, v); return this; }
            Fields.Add(new KeyValuePair<string, SgJVal>(k, v)); return this;
        }
        public SgJObj Obj(string k) => Get(k) as SgJObj;
        public SgJArr Arr(string k) => Get(k) as SgJArr;
        public string Str(string k) => Get(k) is SgJRaw r && r.Text.Length >= 2 && r.Text[0] == '"' ? SgJson.Unquote(r.Text) : null;
        public int Int(string k) => Get(k) is SgJRaw r && int.TryParse(r.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : -1;
    }

    internal static class SgJson
    {
        public static SgJRaw Lit(string t) => new SgJRaw(t);
        public static SgJRaw Num(double v) => new SgJRaw(v == Math.Floor(v) && Math.Abs(v) < 1e9 ? ((long)v).ToString(CultureInfo.InvariantCulture) : v.ToString("R", CultureInfo.InvariantCulture));
        public static SgJRaw Num(int v) => new SgJRaw(v.ToString(CultureInfo.InvariantCulture));
        public static SgJRaw Str(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
                }
            }
            return new SgJRaw(sb.Append('"').ToString());
        }

        public static string Unquote(string q)
        {
            var sb = new StringBuilder();
            for (int i = 1; i < q.Length - 1; i++)
            {
                char c = q[i];
                if (c != '\\') { sb.Append(c); continue; }
                char e = q[++i];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(q.Substring(i + 1, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            return sb.ToString();
        }

        public static SgJVal Parse(string s) { int i = 0; var v = Value(s, ref i); Ws(s, ref i); if (i != s.Length) throw Err(s, i, "trailing text"); return v; }

        static SgJVal Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw Err(s, i, "unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var o = new SgJObj(); i++; Ws(s, ref i);
                if (s[i] == '}') { i++; return o; }
                while (true)
                {
                    Ws(s, ref i);
                    var k = Unquote(StringToken(s, ref i));
                    Ws(s, ref i); if (s[i] != ':') throw Err(s, i, "':' expected"); i++;
                    o.Fields.Add(new KeyValuePair<string, SgJVal>(k, Value(s, ref i)));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return o; }
                    throw Err(s, i, "',' or '}' expected");
                }
            }
            if (c == '[')
            {
                var a = new SgJArr(); i++; Ws(s, ref i);
                if (s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Items.Add(Value(s, ref i));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return a; }
                    throw Err(s, i, "',' or ']' expected");
                }
            }
            if (c == '"') return new SgJRaw(StringToken(s, ref i));
            int st = i;
            while (i < s.Length && "-+.0123456789eEtruefalsn".IndexOf(s[i]) >= 0) i++;
            if (i == st) throw Err(s, i, "value expected");
            return new SgJRaw(s.Substring(st, i - st));
        }

        static string StringToken(string s, ref int i)
        {
            if (s[i] != '"') throw Err(s, i, "string expected");
            int st = i++;
            while (i < s.Length && s[i] != '"') { if (s[i] == '\\') i++; i++; }
            if (i >= s.Length) throw Err(s, st, "unterminated string");
            i++;
            return s.Substring(st, i - st);
        }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        static Exception Err(string s, int i, string what) => new FormatException($"JSON: {what} at {i}");

        /// <summary>Unity's pretty layout (EditorJsonUtility, 4 spaces): never an empty line inside an object.</summary>
        public static void Write(SgJVal v, StringBuilder sb, int depth)
        {
            switch (v)
            {
                case SgJRaw r: sb.Append(r.Text); break;
                case SgJArr a:
                    if (a.Items.Count == 0) { sb.Append("[]"); break; }
                    sb.Append("[\n");
                    for (int i = 0; i < a.Items.Count; i++)
                    {
                        sb.Append(' ', 4 * (depth + 1)); Write(a.Items[i], sb, depth + 1);
                        sb.Append(i + 1 < a.Items.Count ? ",\n" : "\n");
                    }
                    sb.Append(' ', 4 * depth).Append(']');
                    break;
                case SgJObj o:
                    if (o.Fields.Count == 0) { sb.Append("{}"); break; }
                    sb.Append("{\n");
                    for (int i = 0; i < o.Fields.Count; i++)
                    {
                        sb.Append(' ', 4 * (depth + 1)); sb.Append(Str(o.Fields[i].Key).Text).Append(": ");
                        Write(o.Fields[i].Value, sb, depth + 1);
                        sb.Append(i + 1 < o.Fields.Count ? ",\n" : "\n");
                    }
                    sb.Append(' ', 4 * depth).Append('}');
                    break;
            }
        }
    }
}
