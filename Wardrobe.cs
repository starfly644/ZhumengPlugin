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

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>衣柜平面：按靠墙侧和默认深度向鼠标一侧生成，外框不画靠墙的边，内框缩进后分格打叉</summary>
    public class Wardrobe
    {
        public void Run()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            WardrobeSettings settings = WardrobeSettingsStore.Current;

            try
            {
                if (!PromptWall(ed, db, settings, out Point3d wallStart, out Point3d wallEnd)) return;

                var opt = new WardrobeOptions
                {
                    BackOnWall = settings.BackOnWall,
                    LeftOnWall = settings.LeftOnWall,
                    RightOnWall = settings.RightOnWall
                };
                Vector3d toFront = PlaceByMouse(ed, settings, wallStart, wallEnd, opt);
                if (toFront.IsZeroLength()) return;

                settings.BackOnWall = opt.BackOnWall;
                settings.LeftOnWall = opt.LeftOnWall;
                settings.RightOnWall = opt.RightOnWall;
                WardrobeSettingsStore.Save(ed, settings);

                List<Entity> ents = WardrobeGeometry.Build(wallStart, wallEnd, toFront, settings.Depth, opt);
                string layerName = AddToDrawing(db, settings, ents);
                ed.WriteMessage($"\n衣柜已生成 | 长度:{wallStart.DistanceTo(wallEnd):0.##} | 深度:{settings.Depth:0.##} | 图层:{layerName}");
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        private static string AddToDrawing(Database db, WardrobeSettings settings, List<Entity> ents)
        {
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                ObjectId layerId = settings.IsCurrentLayer ? db.Clayer : LayerPrompt.EnsureLayer(tr, db, settings.LayerName);
                string layerName = ((LayerTableRecord)tr.GetObject(layerId, OpenMode.ForRead)).Name;
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                foreach (Entity ent in ents)
                {
                    ent.SetDatabaseDefaults(db);
                    ent.LayerId = layerId;
                    ent.ColorIndex = 256;
                    ent.Linetype = "ByLayer";
                    ent.LineWeight = LineWeight.ByLayer;
                    space.AppendEntity(ent);
                    tr.AddNewlyCreatedDBObject(ent, true);
                }
                tr.Commit();
                return layerName;
            }
        }

        #region 选择靠墙侧

        /// <summary>点选直线或多段线的一段，或输入 P 点两点；返回 WCS 坐标，取消返回 false</summary>
        private static bool PromptWall(Editor ed, Database db, WardrobeSettings settings, out Point3d start, out Point3d end)
        {
            start = end = Point3d.Origin;
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            while (true)
            {
                var opt = new PromptEntityOptions("");
                opt.SetMessageAndKeywords(
                    $"\n选择靠墙侧或 [两点(P)/设置(S)] (深度:{settings.Depth:0.##}, 图层:{settings.LayerText}): ", "P S");
                opt.SetRejectMessage("\n请选择直线或多段线。");
                opt.AddAllowedClass(typeof(Line), true);
                opt.AddAllowedClass(typeof(Polyline), true);
                opt.AllowObjectOnLockedLayer = true;
                PromptEntityResult res = ed.GetEntity(opt);

                if (res.Status == PromptStatus.Keyword)
                {
                    if (res.StringResult == "S")
                    {
                        if (!EditSettings(ed, db, settings)) { ed.WriteMessage("\n已取消"); return false; }
                        continue;
                    }
                    if (PromptTwoPoints(ed, ucs, out start, out end)) return true;
                    ed.WriteMessage("\n已取消");
                    return false;
                }
                if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return false; }

                string error = GetPickedSegment(db, res.ObjectId, res.PickedPoint.TransformBy(ucs), out start, out end);
                if (error == null) return true;
                ed.WriteMessage($"\n{error}");
            }
        }

        private static bool PromptTwoPoints(Editor ed, Matrix3d ucs, out Point3d start, out Point3d end)
        {
            start = end = Point3d.Origin;
            PromptPointResult r1 = ed.GetPoint("\n指定靠墙侧起点: ");
            if (r1.Status != PromptStatus.OK) return false;
            while (true)
            {
                var ppo = new PromptPointOptions("\n指定靠墙侧终点: ") { UseBasePoint = true, BasePoint = r1.Value, UseDashedLine = true };
                PromptPointResult r2 = ed.GetPoint(ppo);
                if (r2.Status != PromptStatus.OK) return false;
                if (r2.Value.DistanceTo(r1.Value) > WardrobeGeometry.Tol)
                {
                    start = r1.Value.TransformBy(ucs);
                    end = r2.Value.TransformBy(ucs);
                    return true;
                }
                ed.WriteMessage("\n两点不能重合。");
            }
        }

        /// <summary>点中的直线段的两端；不是直线段时返回原因</summary>
        private static string GetPickedSegment(Database db, ObjectId id, Point3d picked, out Point3d start, out Point3d end)
        {
            start = end = Point3d.Origin;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                if (obj is Line line)
                {
                    start = line.StartPoint;
                    end = line.EndPoint;
                }
                else if (obj is Polyline pl)
                {
                    double param = pl.GetParameterAtPoint(pl.GetClosestPointTo(picked, false));
                    int segCount = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                    int index = Math.Min(Math.Max((int)Math.Floor(param), 0), segCount - 1);
                    if (pl.GetSegmentType(index) != SegmentType.Line) return "点中的是圆弧段，请选择直线段。";
                    LineSegment3d seg = pl.GetLineSegmentAt(index);
                    start = seg.StartPoint;
                    end = seg.EndPoint;
                }
                tr.Commit();
            }
            return start.DistanceTo(end) > WardrobeGeometry.Tol ? null : "所选线段长度为 0。";
        }

        #endregion

        #region 预览和关键字

        /// <summary>预览并处理 B/Z/Y/Q，返回柜体朝向（墙指向柜门的单位向量），取消返回零向量</summary>
        private static Vector3d PlaceByMouse(Editor ed, WardrobeSettings settings, Point3d wallStart, Point3d wallEnd, WardrobeOptions opt)
        {
            Vector3d dir = (wallEnd - wallStart).GetNormal();
            Vector3d side = dir.RotateBy(Math.PI / 2, Vector3d.ZAxis);
            var jig = new WardrobeJig(wallStart, wallEnd, side, settings.Depth, opt);
            while (true)
            {
                ed.WriteMessage($"\n当前：{opt.Describe()}");
                PromptResult res = ed.Drag(jig);
                if (res.Status == PromptStatus.OK) { jig.Clear(); return jig.ToFront; }
                if (res.Status != PromptStatus.Keyword) { jig.Clear(); ed.WriteMessage("\n已取消"); return new Vector3d(); }

                switch (res.StringResult)
                {
                    case "B": opt.BackOnWall = !opt.BackOnWall; break;
                    case "Z": opt.LeftOnWall = !opt.LeftOnWall; break;
                    case "Y": opt.RightOnWall = !opt.RightOnWall; break;
                    case "Q":
                        if (!PromptNotches(ed, wallStart, wallEnd, jig.ToFront, settings.Depth, opt))
                        {
                            jig.Clear();
                            ed.WriteMessage("\n已取消");
                            return new Vector3d();
                        }
                        break;
                }
                jig.Refresh();
            }
        }

        /// <summary>选切角方式并点取缺口角点；Esc 返回 false</summary>
        private static bool PromptNotches(Editor ed, Point3d wallStart, Point3d wallEnd, Vector3d toFront, double depth, WardrobeOptions opt)
        {
            var pko = new PromptKeywordOptions("");
            pko.SetMessageAndKeywords("\n切角方式 [无(N)/左侧(Z)/右侧(Y)/两侧(L)/中间(M)] <无>: ", "N Z Y L M");
            pko.AllowNone = true;
            PromptResult kr = ed.GetKeywords(pko);
            if (kr.Status == PromptStatus.None) { opt.Notches.Clear(); return true; }
            if (kr.Status != PromptStatus.OK) return false;

            var frame = new WardrobeFrame(wallStart, wallEnd, toFront);
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            string mode = kr.StringResult;
            if (mode == "N") { opt.Notches.Clear(); return true; }

            while (true)
            {
                var notches = new List<WardrobeNotch>();
                if (mode == "Z" || mode == "L")
                {
                    if (!PickPoint(ed, ucs, "\n点取左侧切角的角点: ", frame.At(0, 0), out Point3d p)) return false;
                    frame.ToLocal(p, out double u, out double v);
                    notches.Add(frame.NotchFromLocal(0, u, Math.Abs(v)));
                }
                if (mode == "Y" || mode == "L")
                {
                    if (!PickPoint(ed, ucs, "\n点取右侧切角的角点: ", frame.At(frame.Length, 0), out Point3d p)) return false;
                    frame.ToLocal(p, out double u, out double v);
                    notches.Add(frame.NotchFromLocal(u, frame.Length, Math.Abs(v)));
                }
                if (mode == "M")
                {
                    if (!PickPoint(ed, ucs, "\n点取中间切角的第一个角点: ", null, out Point3d p1)) return false;
                    if (!PickPoint(ed, ucs, "\n点取中间切角的第二个角点: ", p1, out Point3d p2)) return false;
                    frame.ToLocal(p1, out double u1, out double v1);
                    frame.ToLocal(p2, out double u2, out double v2);
                    notches.Add(frame.NotchFromLocal(Math.Min(u1, u2), Math.Max(u1, u2), Math.Max(Math.Abs(v1), Math.Abs(v2))));
                }

                string error = WardrobeGeometry.ValidateNotches(notches, frame.Length, depth);
                if (error == null)
                {
                    opt.Notches.Clear();
                    opt.Notches.AddRange(notches);
                    return true;
                }
                ed.WriteMessage($"\n{error}，请重新点取。");
            }
        }

        private static bool PickPoint(Editor ed, Matrix3d ucs, string message, Point3d? baseWcs, out Point3d wcs)
        {
            wcs = Point3d.Origin;
            var ppo = new PromptPointOptions(message);
            if (baseWcs.HasValue)
            {
                ppo.UseBasePoint = true;
                ppo.BasePoint = baseWcs.Value.TransformBy(ucs.Inverse());
                ppo.UseDashedLine = true;
            }
            PromptPointResult res = ed.GetPoint(ppo);
            if (res.Status != PromptStatus.OK) return false;
            wcs = res.Value.TransformBy(ucs);
            return true;
        }

        /// <summary>鼠标在墙的哪一侧，柜体就画在哪一侧</summary>
        private sealed class WardrobeJig : DrawJig
        {
            private readonly Point3d _start, _end;
            private readonly double _depth;
            private readonly WardrobeOptions _opt;
            private List<Entity> _preview = new List<Entity>();
            private Point3d? _cursor;
            // 每次开始拖动后第一次采样必须返回 OK，否则不会画出预览
            private bool _redraw;

            public Vector3d ToFront { get; private set; }

            public WardrobeJig(Point3d start, Point3d end, Vector3d initialSide, double depth, WardrobeOptions opt)
            {
                _start = start;
                _end = end;
                _depth = depth;
                _opt = opt;
                ToFront = initialSide;
                Refresh();
            }

            public void Refresh()
            {
                Clear();
                _preview = WardrobeGeometry.Build(_start, _end, ToFront, _depth, _opt);
                _redraw = true;
            }

            public void Clear()
            {
                foreach (Entity e in _preview) e.Dispose();
                _preview.Clear();
            }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                var opt = new JigPromptPointOptions("");
                opt.SetMessageAndKeywords("\n指定柜体方向或 [后背(B)/左侧(Z)/右侧(Y)/切角(Q)]: ", "B Z Y Q");
                opt.UserInputControls = UserInputControls.Accept3dCoordinates;
                PromptPointResult res = prompts.AcquirePoint(opt);
                if (res.Status == PromptStatus.Cancel) return SamplerStatus.Cancel;
                if (res.Status != PromptStatus.OK) return SamplerStatus.NoChange;
                if (!_redraw && _cursor.HasValue && _cursor.Value.IsEqualTo(res.Value)) return SamplerStatus.NoChange;
                _cursor = res.Value;

                Vector3d dir = (_end - _start).GetNormal();
                Vector3d toMouse = res.Value - _start;
                double cross = dir.X * toMouse.Y - dir.Y * toMouse.X;
                if (Math.Abs(cross) > WardrobeGeometry.Tol)
                {
                    Vector3d side = dir.RotateBy(cross > 0 ? Math.PI / 2 : -Math.PI / 2, Vector3d.ZAxis);
                    if (!side.IsEqualTo(ToFront))
                    {
                        ToFront = side;
                        Refresh();
                    }
                }
                if (!_redraw) return SamplerStatus.NoChange;
                _redraw = false;
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(Autodesk.AutoCAD.GraphicsInterface.WorldDraw draw)
            {
                foreach (Entity e in _preview) draw.Geometry.Draw(e);
                return true;
            }
        }

        #endregion

        #region 设置

        // 用户按 Esc 时返回 false
        private static bool EditSettings(Editor ed, Database db, WardrobeSettings settings)
        {
            while (true)
            {
                var opt = new PromptKeywordOptions("");
                opt.SetMessageAndKeywords("\n设置 [柜体深度(S)/图层(C)] <返回>: ", "S C");
                opt.AllowNone = true;
                PromptResult res = ed.GetKeywords(opt);
                if (res.Status == PromptStatus.None) return true;
                if (res.Status != PromptStatus.OK) return false;

                bool ok = res.StringResult == "S" ? PromptDepthSetting(ed, settings) : PromptLayerSetting(ed, db, settings);
                if (!ok) return false;
                WardrobeSettingsStore.Save(ed, settings);
            }
        }

        private static bool PromptDepthSetting(Editor ed, WardrobeSettings settings)
        {
            var opt = new PromptDoubleOptions($"\n请设置默认柜体深度 <{settings.Depth:0.##}>: ")
            {
                AllowNone = true,
                AllowZero = false,
                AllowNegative = false
            };
            PromptDoubleResult res = ed.GetDouble(opt);
            if (res.Status == PromptStatus.OK)
            {
                if (res.Value <= 2 * WardrobeGeometry.Inset) ed.WriteMessage($"\n柜体深度须大于 {2 * WardrobeGeometry.Inset}。");
                else settings.Depth = res.Value;
            }
            else if (res.Status != PromptStatus.None) return false;

            ed.WriteMessage($"\n默认柜体深度：{settings.Depth:0.##}");
            return true;
        }

        private static bool PromptLayerSetting(Editor ed, Database db, WardrobeSettings settings)
        {
            LayerAnswer a = LayerPrompt.Ask(ed, db,
                $"\n输入或选择图层 [落地到顶(LT)/落地不到顶(LN)/不落地到顶(NT)/不落地不到顶(NN)/输入名称(N)/当前图层(C)] <{settings.LayerText}>: ",
                "LT LN NT NN N C", settings.IsCurrentLayer ? null : settings.LayerName);
            if (a.Cancelled) return false;
            if (a.UseCurrent) settings.UseCurrentLayer = true;
            else if (a.Keyword != null) { settings.UseCurrentLayer = false; settings.LayerName = WardrobeSettings.LayerPrefix + a.Keyword; }
            else if (a.LayerName != null) { settings.UseCurrentLayer = false; settings.LayerName = a.LayerName; }
            else return true;

            ed.WriteMessage($"\n默认图层：{settings.LayerText}");
            return true;
        }

        #endregion
    }

    /// <summary>柜体的靠墙情况和切角缺口</summary>
    public class WardrobeOptions
    {
        public bool BackOnWall { get; set; } = true;
        public bool LeftOnWall { get; set; }
        public bool RightOnWall { get; set; }
        /// <summary>贴墙的矩形缺口，沿墙位置从靠墙侧起点量起，与柜体朝向无关</summary>
        public List<WardrobeNotch> Notches { get; } = new List<WardrobeNotch>();

        public string Describe()
        {
            string notch = Notches.Count == 0 ? "无" : string.Join("、", Notches.Select(n => $"宽{n.End - n.Start:0.##}×深{n.Depth:0.##}"));
            return $"后背{(BackOnWall ? "靠墙" : "不靠墙")}，左侧{(LeftOnWall ? "靠墙" : "不靠墙")}，右侧{(RightOnWall ? "靠墙" : "不靠墙")}，切角：{notch}";
        }
    }

    public class WardrobeNotch
    {
        /// <summary>距靠墙侧起点的距离</summary>
        public double Start { get; set; }
        public double End { get; set; }
        /// <summary>从墙往柜门方向挖进的深度</summary>
        public double Depth { get; set; }
    }

    /// <summary>
    /// 柜体局部坐标：u 沿墙从左到右（背靠墙、面朝柜门时的左右），v 从墙指向柜门
    /// </summary>
    internal sealed class WardrobeFrame
    {
        public Point3d Origin { get; }
        public Vector3d U { get; }
        public Vector3d V { get; }
        public double Length { get; }
        /// <summary>左端是不是靠墙侧起点</summary>
        public bool StartIsLeft { get; }

        public WardrobeFrame(Point3d wallStart, Point3d wallEnd, Vector3d toFront)
        {
            V = toFront.GetNormal();
            U = V.RotateBy(-Math.PI / 2, Vector3d.ZAxis);
            Length = wallStart.DistanceTo(wallEnd);
            StartIsLeft = (wallEnd - wallStart).DotProduct(U) > 0;
            Origin = StartIsLeft ? wallStart : wallEnd;
        }

        public Point3d At(double u, double v) => Origin + U * u + V * v;

        public void ToLocal(Point3d p, out double u, out double v)
        {
            Vector3d d = p - Origin;
            u = d.DotProduct(U);
            v = d.DotProduct(V);
        }

        /// <summary>沿墙距离（从靠墙侧起点量）与 u 互换</summary>
        public double ToU(double s) => StartIsLeft ? s : Length - s;

        public WardrobeNotch NotchFromLocal(double u0, double u1, double depth)
        {
            double s0 = ToU(u0), s1 = ToU(u1);
            return new WardrobeNotch { Start = Math.Min(s0, s1), End = Math.Max(s0, s1), Depth = depth };
        }
    }

    /// <summary>衣柜的几何计算，只生成图元，不加入图纸</summary>
    public static class WardrobeGeometry
    {
        public const double Tol = 1e-6;
        /// <summary>内框比外框缩进的距离</summary>
        public const double Inset = 30;
        public const double CellLength = 400;

        /// <summary>
        /// 柜长 Lc 对应的格数：小于 400 一格；400~800 两格；超过 800 按 Lc/400 取整等分
        /// </summary>
        public static int CellCount(double length)
        {
            if (length < CellLength) return 1;
            if (length <= 2 * CellLength) return 2;
            return (int)Math.Floor(length / CellLength);
        }

        /// <summary>缺口超出柜体或互相重叠时返回原因，否则 null</summary>
        public static string ValidateNotches(List<WardrobeNotch> notches, double length, double depth)
        {
            foreach (WardrobeNotch n in notches)
            {
                if (n.End - n.Start < Tol) return "切角宽度为 0";
                if (n.Start < -Tol || n.End > length + Tol) return "切角超出了靠墙侧的范围";
                if (n.Depth < Tol) return "切角深度为 0（角点在墙线上）";
                if (n.Depth > depth - Tol) return $"切角深度 {n.Depth:0.##} 不小于柜体深度 {depth:0.##}";
            }
            var sorted = notches.OrderBy(n => n.Start).ToList();
            for (int i = 1; i < sorted.Count; i++)
                if (sorted[i].Start < sorted[i - 1].End + Tol) return "两个切角重叠";
            if (sorted.Count == 1 && sorted[0].Start < Tol && sorted[0].End > length - Tol)
                return "切角占满了整个柜长";
            return null;
        }

        public static List<Entity> Build(Point3d wallStart, Point3d wallEnd, Vector3d toFront, double depth, WardrobeOptions opt)
        {
            var frame = new WardrobeFrame(wallStart, wallEnd, toFront);
            double length = frame.Length;
            double elevation = wallStart.Z;

            // 缺口换到 u 坐标，贴端点的吸附到端点
            var notches = opt.Notches
                .Select(n =>
                {
                    double a = frame.ToU(n.Start), b = frame.ToU(n.End);
                    double u0 = Math.Min(a, b), u1 = Math.Max(a, b);
                    if (u0 < Tol) u0 = 0;
                    if (u1 > length - Tol) u1 = length;
                    return new { U0 = u0, U1 = u1, n.Depth };
                })
                .OrderBy(n => n.U0)
                .ToList();

            // 外轮廓：沿后边从左到右（绕开缺口），再右边、前边、左边
            var loop = new List<Point2d>();
            foreach (var n in notches)
            {
                if (n.U0 > 0) loop.Add(new Point2d(n.U0, 0));
                loop.Add(new Point2d(n.U0, n.Depth));
                loop.Add(new Point2d(n.U1, n.Depth));
                if (n.U1 < length) loop.Add(new Point2d(n.U1, 0));
            }
            if (notches.Count == 0 || notches[0].U0 > 0) loop.Insert(0, new Point2d(0, 0));
            if (notches.Count == 0 || notches[notches.Count - 1].U1 < length) loop.Add(new Point2d(length, 0));
            loop.Add(new Point2d(length, depth));
            loop.Add(new Point2d(0, depth));

            var result = new List<Entity>();
            result.AddRange(OutlinePolylines(loop, opt, length, frame, elevation));

            // 内框：未挖掉的每一段各一个
            double from = 0;
            var spans = new List<KeyValuePair<double, double>>();
            foreach (var n in notches)
            {
                if (n.U0 - from > Tol) spans.Add(new KeyValuePair<double, double>(from, n.U0));
                from = n.U1;
            }
            if (length - from > Tol) spans.Add(new KeyValuePair<double, double>(from, length));

            foreach (var span in spans)
                result.AddRange(InnerFrame(span.Key, span.Value, depth, frame, elevation));
            return result;
        }

        /// <summary>轮廓的每条边，靠墙的不画，连续的边合成一条多段线</summary>
        private static List<Entity> OutlinePolylines(List<Point2d> loop, WardrobeOptions opt, double length, WardrobeFrame frame, double elevation)
        {
            int count = loop.Count;
            var drawn = new bool[count];
            for (int i = 0; i < count; i++)
            {
                Point2d a = loop[i], b = loop[(i + 1) % count];
                bool back = Math.Abs(a.Y) < Tol && Math.Abs(b.Y) < Tol;
                bool left = Math.Abs(a.X) < Tol && Math.Abs(b.X) < Tol;
                bool right = Math.Abs(a.X - length) < Tol && Math.Abs(b.X - length) < Tol;
                drawn[i] = !(back && opt.BackOnWall || left && opt.LeftOnWall || right && opt.RightOnWall);
            }

            var result = new List<Entity>();
            if (drawn.All(d => d))
            {
                result.Add(MakePolyline(loop, frame, elevation, true));
                return result;
            }

            // 从一条不画的边之后开始，依次收集连续画出的边
            int first = Array.IndexOf(drawn, false);
            var run = new List<Point2d>();
            for (int k = 1; k <= count; k++)
            {
                int i = (first + k) % count;
                if (drawn[i])
                {
                    if (run.Count == 0) run.Add(loop[i]);
                    run.Add(loop[(i + 1) % count]);
                }
                else if (run.Count > 0)
                {
                    result.Add(MakePolyline(run, frame, elevation, false));
                    run = new List<Point2d>();
                }
            }
            if (run.Count > 0) result.Add(MakePolyline(run, frame, elevation, false));
            return result;
        }

        /// <summary>u0~u1 这一段的内框（缩进 30）、分隔线和每格的两条对角线</summary>
        private static List<Entity> InnerFrame(double u0, double u1, double depth, WardrobeFrame frame, double elevation)
        {
            var result = new List<Entity>();
            double x0 = u0 + Inset, x1 = u1 - Inset, y0 = Inset, y1 = depth - Inset;
            if (x1 - x0 < Tol || y1 - y0 < Tol) return result;

            result.Add(MakePolyline(new List<Point2d>
            {
                new Point2d(x0, y0), new Point2d(x1, y0), new Point2d(x1, y1), new Point2d(x0, y1)
            }, frame, elevation, true));

            int cells = CellCount(u1 - u0);
            double w = (x1 - x0) / cells;
            for (int c = 0; c < cells; c++)
            {
                double a = x0 + w * c, b = c == cells - 1 ? x1 : x0 + w * (c + 1);
                if (c > 0) result.Add(MakeLine(a, y0, a, y1, frame, elevation));
                result.Add(MakeLine(a, y0, b, y1, frame, elevation));
                result.Add(MakeLine(a, y1, b, y0, frame, elevation));
            }
            return result;
        }

        private static Polyline MakePolyline(List<Point2d> local, WardrobeFrame frame, double elevation, bool closed)
        {
            var pl = new Polyline();
            for (int i = 0; i < local.Count; i++)
            {
                Point3d p = frame.At(local[i].X, local[i].Y);
                pl.AddVertexAt(i, new Point2d(p.X, p.Y), 0, 0, 0);
            }
            pl.Elevation = elevation;
            pl.Closed = closed;
            return pl;
        }

        private static Line MakeLine(double u0, double v0, double u1, double v1, WardrobeFrame frame, double elevation)
        {
            Point3d a = frame.At(u0, v0), b = frame.At(u1, v1);
            return new Line(new Point3d(a.X, a.Y, elevation), new Point3d(b.X, b.Y, elevation));
        }
    }

    /// <summary>衣柜命令的设置</summary>
    [DataContract]
    public class WardrobeSettings
    {
        public const double DefaultDepth = 600;
        public const string LayerPrefix = "NEW-FF-固定家具-";
        public const string DefaultLayer = LayerPrefix + "LT";

        [DataMember(Order = 1)] public double Depth { get; set; }
        [DataMember(Order = 2)] public bool UseCurrentLayer { get; set; }
        /// <summary>固定图层名，UseCurrentLayer 为 false 时使用</summary>
        [DataMember(Order = 3)] public string LayerName { get; set; }
        [DataMember(Order = 4)] public bool BackOnWall { get; set; }
        [DataMember(Order = 5)] public bool LeftOnWall { get; set; }
        [DataMember(Order = 6)] public bool RightOnWall { get; set; }

        public WardrobeSettings() { SetDefaults(); }

        // DataContract 反序列化不调用构造函数，缺失字段靠这里补默认值
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context) { SetDefaults(); }

        private void SetDefaults()
        {
            Depth = DefaultDepth;
            LayerName = DefaultLayer;
            BackOnWall = true;
        }

        public bool IsCurrentLayer => UseCurrentLayer || string.IsNullOrWhiteSpace(LayerName);
        public string LayerText => IsCurrentLayer ? "当前图层" : LayerName;
    }

    /// <summary>读写 %AppData%\ZhuMeng\qw.json</summary>
    public static class WardrobeSettingsStore
    {
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZhuMeng", "qw.json");

        private static WardrobeSettings _current;

        public static WardrobeSettings Current => _current ?? (_current = Load());

        private static WardrobeSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    using (FileStream fs = File.OpenRead(ConfigPath))
                    {
                        var s = (WardrobeSettings)new DataContractJsonSerializer(typeof(WardrobeSettings)).ReadObject(fs);
                        if (s != null)
                        {
                            if (s.Depth <= 2 * WardrobeGeometry.Inset) s.Depth = WardrobeSettings.DefaultDepth;
                            if (s.LayerName == null) s.LayerName = WardrobeSettings.DefaultLayer;
                            return s;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // 文件损坏时按默认设置
            }
            return new WardrobeSettings();
        }

        public static void Save(Editor ed, WardrobeSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                using (FileStream fs = File.Create(ConfigPath))
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(WardrobeSettings)).WriteObject(writer, settings);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n保存设置失败：{ex.Message}");
            }
        }
    }
}
