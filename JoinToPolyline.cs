using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using GI = Autodesk.AutoCAD.GraphicsInterface;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>把首尾严格相连的直线、圆弧、多段线合并成一条多段线，并检查是否闭合</summary>
    public class JoinToPolyline
    {
        private const string TypeFilter = "LINE,ARC,LWPOLYLINE";

        public void Run()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            JoinToPolylineSettings settings = JoinToPolylineSettingsStore.Current;

            List<ObjectId> ids = Select(ed, db, settings);
            if (ids == null) return;

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    List<Curve> ents = ids.Select(id => tr.GetObject(id, OpenMode.ForRead) as Curve).Where(c => c != null).ToList();
                    if (ents.Count == 0) return;
                    if (ents.Count == 1 && ents[0] is Polyline only)
                    {
                        if (HandleSinglePolyline(ed, only)) tr.Commit();
                        return;
                    }
                    if (ents.OfType<Polyline>().Any(p => p.Closed))
                    {
                        ed.WriteMessage("\n所选图形中包含已闭合的多段线，无法与其他图形合并。");
                        return;
                    }

                    Vector3d normal = PolylineChain.GetNormal(ents);
                    List<ChainPiece> pieces = ents.Select(c => ChainPiece.From(c, normal)).Where(p => p.Segs.Count > 0).ToList();
                    if (pieces.Count == 0) { ed.WriteMessage("\n所选图形长度为零。"); return; }
                    if (!PolylineChain.IsPlanar(ents, pieces, normal)) { ed.WriteMessage("\n所选图形不在同一平面上，无法合并。"); return; }

                    ChainResult chain = PolylineChain.Build(pieces);
                    List<ChainSeg> segments = chain.Segments;
                    bool closedLoop = chain.Closed;
                    var gaps = new List<ChainGap>();
                    if (chain.Problem != null)
                    {
                        var crossings = new List<Point3d>();
                        if (chain.Parts != null)
                        {
                            segments = PolylineChain.BridgeLoop(chain.Parts, gaps);
                            crossings = PolylineChain.FindCrossings(segments, gaps, normal);
                        }
                        if (!ShowProblem(ed, chain, gaps, crossings)) return;
                        closedLoop = segments[0].A.DistanceTo(segments[segments.Count - 1].B) < PolylineChain.Tol;
                    }

                    // 断开时按了 C：补连接线后直接闭合，不再询问
                    bool closeWithLine = gaps.Count > 0 && !closedLoop;
                    if (!closedLoop && !closeWithLine)
                    {
                        bool? close = AskClose(ed, segments[0].A, segments[segments.Count - 1].B);
                        if (close == null) { ed.WriteMessage("\n已取消"); return; }
                        closeWithLine = close.Value;
                    }

                    if (!ResolveLayer(ed, db, ents, settings, out string layerName)) { ed.WriteMessage("\n已取消"); return; }

                    Polyline pl = PolylineChain.BuildPolyline(segments, normal, closedLoop, closeWithLine);
                    pl.SetPropertiesFrom(ents[0]);
                    pl.LayerId = layerName == null ? db.Clayer : LayerPrompt.EnsureLayer(tr, db, layerName);
                    var space = (BlockTableRecord)tr.GetObject(ents[0].OwnerId, OpenMode.ForWrite);
                    space.AppendEntity(pl);
                    tr.AddNewlyCreatedDBObject(pl, true);
                    foreach (Curve c in ents)
                    {
                        c.UpgradeOpen();
                        c.Erase();
                    }
                    string finalLayer = pl.Layer;
                    int segCount = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                    tr.Commit();

                    string bridged = gaps.Count > 0 ? $"，其中补连接线 {gaps.Count} 段" : "";
                    ed.WriteMessage($"\n已将 {ents.Count} 个图形合并为{(pl.Closed ? "闭合" : "不闭合")}多段线（{segCount} 段{bridged}），图层：{finalLayer}");
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        // 用户按 Esc 时返回 null
        private static List<ObjectId> Select(Editor ed, Database db, JoinToPolylineSettings settings)
        {
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TypeFilter) });
            while (true)
            {
                var opt = new PromptSelectionOptions();
                opt.Keywords.Add("S", "S", "设置(S)");
                string prompt = $"\n选择图形或 {opt.Keywords.GetDisplayString(true)} (图层不一致时:{settings.ModeText}): ";
                opt.MessageForAdding = prompt;
                bool wantSettings = false;
                opt.KeywordInput += (s, e) =>
                {
                    wantSettings = true;
                    // 抛异常是结束选择、回到命令里处理关键字的常用办法
                    throw new Autodesk.AutoCAD.Runtime.Exception(Autodesk.AutoCAD.Runtime.ErrorStatus.OK);
                };

                PromptSelectionResult res = null;
                try
                {
                    res = ed.GetSelection(opt, filter);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) when (wantSettings)
                {
                }

                if (wantSettings)
                {
                    if (!EditSettings(ed, db, settings)) { ed.WriteMessage("\n已取消"); return null; }
                    continue;
                }
                if (res == null || res.Status != PromptStatus.OK) return null;
                return res.Value.GetObjectIds().ToList();
            }
        }

        // 用户按 Esc 时返回 false
        private static bool EditSettings(Editor ed, Database db, JoinToPolylineSettings settings)
        {
            LayerAnswer a = LayerPrompt.Ask(ed, db,
                $"\n图层不一致时 [每次询问(A)/第一个图形(F)/当前图层(C)/指定图层(N)] 或选择图形取其图层 <{settings.ModeText}>: ",
                "A F C N", settings.Mode == MixedLayerMode.Fixed ? settings.LayerName : null);
            if (a.Cancelled) return false;
            if (a.Keyword == "A") settings.Mode = MixedLayerMode.Ask;
            else if (a.Keyword == "F") settings.Mode = MixedLayerMode.First;
            else if (a.UseCurrent) settings.Mode = MixedLayerMode.Current;
            else if (a.LayerName != null) { settings.Mode = MixedLayerMode.Fixed; settings.LayerName = a.LayerName; }
            else return true;

            JoinToPolylineSettingsStore.Save(ed, settings);
            ed.WriteMessage($"\n图层不一致时：{settings.ModeText}");
            return true;
        }

        /// <summary>只选了一条多段线：直接在原图形上修改。返回 true 表示有修改需要提交</summary>
        private static bool HandleSinglePolyline(Editor ed, Polyline pl)
        {
            if (pl.Closed) { ed.WriteMessage("\n已是闭合多段线。"); return false; }

            if (pl.NumberOfVertices > 2 && pl.StartPoint.DistanceTo(pl.EndPoint) < PolylineChain.Tol)
            {
                pl.UpgradeOpen();
                pl.RemoveVertexAt(pl.NumberOfVertices - 1);
                pl.Closed = true;
                ed.WriteMessage("\n首尾重合，已转换为闭合多段线。");
                return true;
            }

            bool? close = AskClose(ed, pl.StartPoint, pl.EndPoint);
            if (close == null) { ed.WriteMessage("\n已取消"); return false; }
            if (!close.Value) { ed.WriteMessage("\n保持为不闭合多段线。"); return false; }
            pl.UpgradeOpen();
            pl.Closed = true;
            ed.WriteMessage("\n已闭合多段线。");
            return true;
        }

        // 标出缺口两端并询问；回车为不闭合，Esc 返回 null
        private static bool? AskClose(Editor ed, Point3d start, Point3d end)
        {
            using (var marks = new Markers(ed))
            {
                marks.Add(start);
                marks.Add(end);
                var opt = new PromptKeywordOptions("");
                opt.SetMessageAndKeywords(
                    $"\n图形不闭合，缺口长度 {start.DistanceTo(end):0.###}（已用红圈标出两端） [闭合(C)/不闭合(B)] <B>: ", "C B");
                opt.AllowNone = true;
                PromptResult res = ed.GetKeywords(opt);
                if (res.Status == PromptStatus.None) return false;
                if (res.Status != PromptStatus.OK) return null;
                return res.StringResult == "C";
            }
        }

        /// <summary>标出问题位置；gaps 不为空时可按 C 补连接线并闭合，返回 true 表示用户选择了 C</summary>
        private static bool ShowProblem(Editor ed, ChainResult chain, List<ChainGap> gaps, List<Point3d> crossings)
        {
            Matrix3d toUcs = ed.CurrentUserCoordinateSystem.Inverse();
            string Xy(Point3d p)
            {
                Point3d u = p.TransformBy(toUcs);
                return $"{u.X:0.###}, {u.Y:0.###}";
            }

            using (var marks = new Markers(ed))
            {
                foreach (Point3d p in chain.ProblemPoints) marks.Add(p);
                foreach (ChainGap g in gaps) marks.AddLine(g.A, g.B);
                foreach (Point3d p in crossings) marks.Add(p);

                ed.WriteMessage($"\n{chain.Problem}");
                foreach (Point3d p in chain.ProblemPoints.Take(10)) ed.WriteMessage($"\n  位置：{Xy(p)}");
                if (chain.ProblemPoints.Count > 10) ed.WriteMessage($"\n  …… 共 {chain.ProblemPoints.Count} 处");

                if (gaps.Count == 0)
                {
                    if (chain.ProblemPoints.Count > 0)
                        ed.GetString(new PromptStringOptions("\n已用红圈标出问题位置，按回车结束: ") { AllowSpaces = false });
                    return false;
                }

                ed.WriteMessage($"\n按 C 将补 {gaps.Count} 段直线并闭合（黄线，按总长最短连成一个环）：");
                for (int i = 0; i < gaps.Count; i++)
                {
                    ChainGap g = gaps[i];
                    ed.WriteMessage($"\n  连接 {i + 1}：{Xy(g.A)} → {Xy(g.B)}，长度 {g.A.DistanceTo(g.B):0.###}{(g.Closing ? "（闭合线）" : "")}");
                }

                string message = "\n已用红圈标出问题位置，按回车结束或者按C闭合: ";
                if (crossings.Count > 0)
                {
                    ed.WriteMessage($"\n注意：连接线与图形有 {crossings.Count} 处交叉（已用红圈标出）：");
                    foreach (Point3d p in crossings.Take(10)) ed.WriteMessage($"\n  交叉：{Xy(p)}");
                    message = "\n连接线与原图形有交叉，按回车结束或者按C仍然闭合: ";
                }

                var opt = new PromptKeywordOptions(message)
                {
                    AllowNone = true,
                    AppendKeywordsToMessage = false
                };
                opt.Keywords.Add("C");
                PromptResult res = ed.GetKeywords(opt);
                return res.Status == PromptStatus.OK && res.StringResult == "C";
            }
        }

        // 返回 false 表示取消；layerName 为 null 表示用当前图层
        private static bool ResolveLayer(Editor ed, Database db, List<Curve> ents, JoinToPolylineSettings settings, out string layerName)
        {
            List<string> layers = ents.Select(e => e.Layer).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string first = layers[0];
            layerName = first;
            if (layers.Count == 1) return true;

            switch (settings.Mode)
            {
                case MixedLayerMode.First:
                    return true;
                case MixedLayerMode.Current:
                    layerName = null;
                    return true;
                case MixedLayerMode.Fixed when !string.IsNullOrWhiteSpace(settings.LayerName):
                    layerName = settings.LayerName;
                    return true;
            }

            string list = string.Join("、", layers.Take(5)) + (layers.Count > 5 ? " 等" : "");
            LayerAnswer a = LayerPrompt.Ask(ed, db,
                $"\n所选图形在 {layers.Count} 个图层上（{list}）。指定合并后的图层或选择图形 [第一个图形(F)/当前图层(C)/输入名称(N)] <{first}>: ",
                "F C N", first);
            if (a.Cancelled) return false;
            if (a.UseCurrent) layerName = null;
            else if (a.LayerName != null) layerName = a.LayerName;
            return true;
        }

        /// <summary>红色临时圆圈和黄色临时直线，Dispose 时清除</summary>
        private sealed class Markers : IDisposable
        {
            private readonly List<Entity> _items = new List<Entity>();
            private readonly Vector3d _normal;
            private readonly double _radius;

            public Markers(Editor ed)
            {
                _normal = ed.GetCurrentView().ViewDirection.GetNormal();
                _radius = Convert.ToDouble(Application.GetSystemVariable("VIEWSIZE")) / 50;
            }

            public void Add(Point3d p) => Show(new Circle(p, _normal, _radius) { ColorIndex = 1 });

            public void AddLine(Point3d a, Point3d b) => Show(new Line(a, b) { ColorIndex = 2 });

            private void Show(Entity ent)
            {
                GI.TransientManager.CurrentTransientManager.AddTransient(ent, GI.TransientDrawingMode.DirectTopmost, 128, new IntegerCollection());
                _items.Add(ent);
            }

            public void Dispose()
            {
                foreach (Entity ent in _items)
                {
                    GI.TransientManager.CurrentTransientManager.EraseTransient(ent, new IntegerCollection());
                    ent.Dispose();
                }
                _items.Clear();
            }
        }
    }

    /// <summary>多段线的一段：起点、终点和相对平面法向的凸度</summary>
    internal struct ChainSeg
    {
        public Point3d A;
        public Point3d B;
        public double Bulge;

        public ChainSeg Reversed() => new ChainSeg { A = B, B = A, Bulge = -Bulge };
    }

    /// <summary>一个原图形拆出的若干段，可整体反向</summary>
    internal sealed class ChainPiece
    {
        public List<ChainSeg> Segs { get; } = new List<ChainSeg>();
        public Point3d Start => Segs[0].A;
        public Point3d End => Segs[Segs.Count - 1].B;

        public void Reverse()
        {
            Segs.Reverse();
            for (int i = 0; i < Segs.Count; i++) Segs[i] = Segs[i].Reversed();
        }

        public static ChainPiece From(Curve curve, Vector3d normal)
        {
            var piece = new ChainPiece();
            switch (curve)
            {
                case Line line:
                    piece.Add(line.StartPoint, line.EndPoint, 0);
                    break;
                case Arc arc:
                    double bulge = Math.Tan(arc.TotalAngle / 4);
                    piece.Add(arc.StartPoint, arc.EndPoint, arc.Normal.DotProduct(normal) < 0 ? -bulge : bulge);
                    break;
                case Polyline pl:
                    int n = pl.NumberOfVertices;
                    int count = pl.Closed ? n : n - 1;
                    double sign = pl.Normal.DotProduct(normal) < 0 ? -1 : 1;
                    for (int i = 0; i < count; i++)
                        piece.Add(pl.GetPoint3dAt(i), pl.GetPoint3dAt((i + 1) % n), sign * pl.GetBulgeAt(i));
                    break;
            }
            return piece;
        }

        private void Add(Point3d a, Point3d b, double bulge)
        {
            if (a.DistanceTo(b) >= PolylineChain.Tol) Segs.Add(new ChainSeg { A = a, B = b, Bulge = bulge });
        }
    }

    /// <summary>补上的连接线；Closing 表示最后从终点回到起点的闭合线</summary>
    internal sealed class ChainGap
    {
        public Point3d A { get; set; }
        public Point3d B { get; set; }
        public bool Closing { get; set; }
    }

    internal sealed class ChainResult
    {
        public List<ChainSeg> Segments { get; } = new List<ChainSeg>();
        public bool Closed { get; set; }
        /// <summary>无法合并的原因，可以合并时为 null</summary>
        public string Problem { get; set; }
        public List<Point3d> ProblemPoints { get; } = new List<Point3d>();
        /// <summary>中间断开、可以补连接线时的各部分（每部分是一条链），否则为 null</summary>
        public List<List<ChainSeg>> Parts { get; set; }
    }

    internal static class PolylineChain
    {
        /// <summary>端点重合的判断距离，只用来消除浮点误差</summary>
        public const double Tol = 1e-6;

        /// <summary>第一个圆弧或多段线的法向；全是直线时取直线所在平面的法向，默认 Z 轴</summary>
        public static Vector3d GetNormal(List<Curve> curves)
        {
            foreach (Curve c in curves)
            {
                if (c is Arc arc) return arc.Normal;
                if (c is Polyline pl) return pl.Normal;
            }
            List<Vector3d> dirs = curves.OfType<Line>().Select(l => l.EndPoint - l.StartPoint)
                                        .Where(v => v.Length > Tol).ToList();
            for (int i = 0; i < dirs.Count; i++)
            {
                for (int j = i + 1; j < dirs.Count; j++)
                {
                    Vector3d cross = dirs[i].CrossProduct(dirs[j]);
                    if (cross.Length > 1e-9 * dirs[i].Length * dirs[j].Length)
                    {
                        cross = cross.GetNormal();
                        return cross.DotProduct(Vector3d.ZAxis) < 0 ? cross.Negate() : cross;
                    }
                }
            }
            if (dirs.Count > 0 && dirs[0].IsPerpendicularTo(Vector3d.ZAxis)) return Vector3d.ZAxis;
            return dirs.Count > 0 ? dirs[0].GetPerpendicularVector().GetNormal() : Vector3d.ZAxis;
        }

        public static bool IsPlanar(List<Curve> curves, List<ChainPiece> pieces, Vector3d normal)
        {
            foreach (Curve c in curves)
            {
                Vector3d n = c is Arc arc ? arc.Normal : c is Polyline pl ? pl.Normal : normal;
                if (Math.Abs(Math.Abs(n.DotProduct(normal)) - 1) > 1e-9) return false;
            }
            Point3d origin = pieces[0].Start;
            foreach (ChainSeg s in pieces.SelectMany(p => p.Segs))
            {
                if (Math.Abs((s.A - origin).DotProduct(normal)) > Tol) return false;
                if (Math.Abs((s.B - origin).DotProduct(normal)) > Tol) return false;
            }
            return true;
        }

        /// <summary>按端点严格相连排成一条链；有分叉或断开时设置 Problem</summary>
        public static ChainResult Build(List<ChainPiece> pieces)
        {
            var result = new ChainResult();
            var nodes = new List<Point3d>();
            int NodeOf(Point3d p)
            {
                for (int k = 0; k < nodes.Count; k++)
                    if (nodes[k].DistanceTo(p) < Tol) return k;
                nodes.Add(p);
                return nodes.Count - 1;
            }

            int n = pieces.Count;
            var s = new int[n];
            var e = new int[n];
            for (int i = 0; i < n; i++)
            {
                s[i] = NodeOf(pieces[i].Start);
                e[i] = NodeOf(pieces[i].End);
            }
            var degree = new int[nodes.Count];
            for (int i = 0; i < n; i++) { degree[s[i]]++; degree[e[i]]++; }

            List<int> branches = Enumerable.Range(0, nodes.Count).Where(k => degree[k] >= 3).ToList();
            if (branches.Count > 0)
            {
                result.Problem = $"有 {branches.Count} 处分叉（一个端点连了 3 个以上图形），无法合并。";
                result.ProblemPoints.AddRange(branches.Select(k => nodes[k]));
                return result;
            }

            List<int> ends = Enumerable.Range(0, nodes.Count).Where(k => degree[k] == 1).ToList();
            var used = new bool[n];
            int usedCount = 0;
            var parts = new List<List<ChainSeg>>();
            bool hasLoop = false;
            while (usedCount < n)
            {
                // 优先从自由端点出发；没有自由端点的部分是一个环
                int start = -1;
                foreach (int k in ends)
                {
                    if (Enumerable.Range(0, n).Any(i => !used[i] && (s[i] == k || e[i] == k))) { start = k; break; }
                }
                bool loop = start < 0;
                if (loop) start = s[Array.IndexOf(used, false)];
                hasLoop |= loop;

                var part = new List<ChainSeg>();
                int current = start;
                while (true)
                {
                    int next = -1;
                    for (int i = 0; i < n && next < 0; i++)
                        if (!used[i] && (s[i] == current || e[i] == current)) next = i;
                    if (next < 0) break;

                    if (s[next] != current)
                    {
                        pieces[next].Reverse();
                        int t = s[next]; s[next] = e[next]; e[next] = t;
                    }
                    part.AddRange(pieces[next].Segs);
                    used[next] = true;
                    usedCount++;
                    current = e[next];
                }
                parts.Add(part);
            }

            if (parts.Count == 1)
            {
                result.Segments.AddRange(parts[0]);
                result.Closed = ends.Count == 0;
                return result;
            }

            if (hasLoop)
            {
                result.Problem = "所选图形中有一部分已经首尾相连成环，与其他部分互不相连，无法合并。";
                if (ends.Count > 0) result.ProblemPoints.AddRange(ends.Select(k => nodes[k]));
                else result.ProblemPoints.AddRange(parts.Select(p => p[0].A));
                return result;
            }

            result.Problem = $"图形之间有断开，共 {ends.Count} 个端点没有和其他图形相连，无法合并。";
            result.ProblemPoints.AddRange(ends.Select(k => nodes[k]));
            result.Parts = parts;
            return result;
        }

        /// <summary>部分数不超过这个值时穷举所有顺序和方向，否则用最近邻加 2-opt</summary>
        private const int ExhaustiveLimit = 8;

        /// <summary>
        /// 把断开的各部分排成一个环（每部分可正可反），使所有连接线（含最后的闭合线）总长最短。
        /// 总长最短的环里连接线之间不会互相交叉。返回不含闭合线的链，gaps 返回全部连接线，闭合线在最后。
        /// </summary>
        public static List<ChainSeg> BridgeLoop(List<List<ChainSeg>> parts, List<ChainGap> gaps)
        {
            int k = parts.Count;
            Point3d[] starts = parts.Select(p => p[0].A).ToArray();
            Point3d[] ends = parts.Select(p => p[p.Count - 1].B).ToArray();
            Point3d Head(int i, bool reversed) => reversed ? ends[i] : starts[i];
            Point3d Tail(int i, bool reversed) => reversed ? starts[i] : ends[i];

            double TourCost(int[] ord, bool[] rv)
            {
                double c = 0;
                for (int p = 0; p < k; p++)
                    c += Tail(ord[p], rv[p]).DistanceTo(Head(ord[(p + 1) % k], rv[(p + 1) % k]));
                return c;
            }

            var order = new int[k];
            var rev = new bool[k];
            if (k <= ExhaustiveLimit)
            {
                // 第 0 部分固定在开头且不反向，可去掉环的旋转和整体反向带来的重复
                var curOrder = new int[k];
                var curRev = new bool[k];
                var used = new bool[k];
                used[0] = true;
                double best = double.MaxValue;
                void Search(int pos, double cost)
                {
                    if (cost >= best) return;
                    if (pos == k)
                    {
                        double total = cost + Tail(curOrder[k - 1], curRev[k - 1]).DistanceTo(Head(0, false));
                        if (total < best)
                        {
                            best = total;
                            Array.Copy(curOrder, order, k);
                            Array.Copy(curRev, rev, k);
                        }
                        return;
                    }
                    Point3d prev = Tail(curOrder[pos - 1], curRev[pos - 1]);
                    for (int i = 1; i < k; i++)
                    {
                        if (used[i]) continue;
                        used[i] = true;
                        curOrder[pos] = i;
                        foreach (bool r in new[] { false, true })
                        {
                            curRev[pos] = r;
                            Search(pos + 1, cost + prev.DistanceTo(Head(i, r)));
                        }
                        used[i] = false;
                    }
                }
                Search(1, 0);
            }
            else
            {
                // 最近邻得到初始环
                var used = new bool[k];
                used[0] = true;
                for (int pos = 1; pos < k; pos++)
                {
                    Point3d prev = Tail(order[pos - 1], rev[pos - 1]);
                    double best = double.MaxValue;
                    for (int i = 1; i < k; i++)
                    {
                        if (used[i]) continue;
                        foreach (bool r in new[] { false, true })
                        {
                            double d = prev.DistanceTo(Head(i, r));
                            if (d < best) { best = d; order[pos] = i; rev[pos] = r; }
                        }
                    }
                    used[order[pos]] = true;
                }

                // 2-opt：把一段整体反向（顺序倒过来、每部分方向翻转），总长变短就保留
                bool improved = true;
                while (improved)
                {
                    improved = false;
                    double cost = TourCost(order, rev);
                    for (int i = 1; i < k - 1 && !improved; i++)
                    {
                        for (int j = i + 1; j < k && !improved; j++)
                        {
                            ReverseRange(order, rev, i, j);
                            double c = TourCost(order, rev);
                            if (c < cost - 1e-9) improved = true;
                            else ReverseRange(order, rev, i, j);
                        }
                    }
                }
            }

            var segs = new List<ChainSeg>();
            for (int p = 0; p < k; p++)
            {
                List<ChainSeg> part = rev[p] ? ReversedPart(parts[order[p]]) : parts[order[p]];
                if (p > 0)
                {
                    Point3d from = segs[segs.Count - 1].B, to = part[0].A;
                    if (from.DistanceTo(to) >= Tol)
                    {
                        segs.Add(new ChainSeg { A = from, B = to, Bulge = 0 });
                        gaps.Add(new ChainGap { A = from, B = to });
                    }
                }
                segs.AddRange(part);
            }
            Point3d last = segs[segs.Count - 1].B, first = segs[0].A;
            if (last.DistanceTo(first) >= Tol) gaps.Add(new ChainGap { A = last, B = first, Closing = true });
            return segs;
        }

        private static void ReverseRange(int[] order, bool[] rev, int i, int j)
        {
            Array.Reverse(order, i, j - i + 1);
            Array.Reverse(rev, i, j - i + 1);
            for (int p = i; p <= j; p++) rev[p] = !rev[p];
        }

        /// <summary>连接线与其他各段（含其他连接线）的交叉点，不含连接线自身两端</summary>
        public static List<Point3d> FindCrossings(List<ChainSeg> segs, List<ChainGap> gaps, Vector3d normal)
        {
            var all = new List<ChainSeg>(segs);
            ChainGap closing = gaps.FirstOrDefault(g => g.Closing);
            if (closing != null) all.Add(new ChainSeg { A = closing.A, B = closing.B, Bulge = 0 });

            var result = new List<Point3d>();
            foreach (ChainGap g in gaps)
            {
                using (var line = new Line(g.A, g.B))
                {
                    foreach (ChainSeg s in all)
                    {
                        if (s.Bulge == 0 && s.A.DistanceTo(g.A) < Tol && s.B.DistanceTo(g.B) < Tol) continue;
                        var pts = new Point3dCollection();
                        using (Polyline seg = BuildPolyline(new List<ChainSeg> { s }, normal, false, false))
                        {
                            try { line.IntersectWith(seg, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero); }
                            catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                        }
                        foreach (Point3d p in pts)
                        {
                            if (p.DistanceTo(g.A) < Tol || p.DistanceTo(g.B) < Tol) continue;
                            if (!result.Any(q => q.DistanceTo(p) < Tol)) result.Add(p);
                        }
                    }
                }
            }
            return result;
        }

        private static List<ChainSeg> ReversedPart(List<ChainSeg> part)
        {
            var r = new List<ChainSeg>(part.Count);
            for (int i = part.Count - 1; i >= 0; i--) r.Add(part[i].Reversed());
            return r;
        }

        /// <param name="closedLoop">首尾已重合：最后一个点与起点重复，不再添加</param>
        /// <param name="closeWithLine">首尾不重合但要闭合：由 Closed 自动补一条直线段</param>
        public static Polyline BuildPolyline(List<ChainSeg> segs, Vector3d normal, bool closedLoop, bool closeWithLine)
        {
            Matrix3d toPlane = Matrix3d.WorldToPlane(normal);
            var pl = new Polyline { Normal = normal };
            pl.Elevation = segs[0].A.TransformBy(toPlane).Z;
            int index = 0;
            foreach (ChainSeg seg in segs)
            {
                Point3d p = seg.A.TransformBy(toPlane);
                pl.AddVertexAt(index++, new Point2d(p.X, p.Y), seg.Bulge, 0, 0);
            }
            if (!closedLoop)
            {
                Point3d p = segs[segs.Count - 1].B.TransformBy(toPlane);
                pl.AddVertexAt(index, new Point2d(p.X, p.Y), 0, 0, 0);
            }
            pl.Closed = closedLoop || closeWithLine;
            return pl;
        }
    }

    public enum MixedLayerMode
    {
        Ask = 0,
        First = 1,
        Current = 2,
        Fixed = 3,
    }

    /// <summary>XXC 命令的设置</summary>
    [DataContract]
    public class JoinToPolylineSettings
    {
        /// <summary>所选图形不在同一图层时的处理方式</summary>
        [DataMember(Order = 1)] public MixedLayerMode Mode { get; set; } = MixedLayerMode.Ask;
        /// <summary>Mode 为 Fixed 时使用的图层名</summary>
        [DataMember(Order = 2)] public string LayerName { get; set; } = "";

        public string ModeText
        {
            get
            {
                switch (Mode)
                {
                    case MixedLayerMode.First: return "第一个图形的图层";
                    case MixedLayerMode.Current: return "当前图层";
                    case MixedLayerMode.Fixed when !string.IsNullOrWhiteSpace(LayerName): return "图层 " + LayerName;
                    default: return "每次询问";
                }
            }
        }
    }

    /// <summary>读写 %AppData%\ZhuMeng\xxc.json</summary>
    public static class JoinToPolylineSettingsStore
    {
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZhuMeng", "xxc.json");

        private static JoinToPolylineSettings _current;

        public static JoinToPolylineSettings Current => _current ?? (_current = Load());

        private static JoinToPolylineSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    using (FileStream fs = File.OpenRead(ConfigPath))
                    {
                        var s = (JoinToPolylineSettings)new DataContractJsonSerializer(typeof(JoinToPolylineSettings)).ReadObject(fs);
                        if (s != null)
                        {
                            if (s.LayerName == null) s.LayerName = "";
                            return s;
                        }
                    }
                }
            }
            catch (System.Exception)
            {
                // 文件损坏时按默认设置
            }
            return new JoinToPolylineSettings();
        }

        public static void Save(Editor ed, JoinToPolylineSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                using (FileStream fs = File.Create(ConfigPath))
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(JoinToPolylineSettings)).WriteObject(writer, settings);
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n保存设置失败：{ex.Message}");
            }
        }
    }
}
