using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>衣柜平面：按靠墙侧和默认深度向鼠标一侧生成，外框内缩 30 为内框，按柜长分格打叉，生成为以柜体名称命名的块</summary>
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
                if (!PromptWall(ed, out Point3d wallStart, out Point3d wallEnd)) return;

                Vector3d toFront = PlaceByMouse(ed, db, settings, wallStart, wallEnd);
                if (toFront.IsZeroLength()) return;

                string height = PromptHeight(ed, settings);
                if (height == null) return;
                if (!PromptHeightValue(ed, settings, out double heightValue)) return;
                string name = PromptName(ed, settings);
                if (name == null) return;

                var frame = new WardrobeBlockFrame(wallStart, wallEnd, toFront);
                if (!PromptBasePoint(ed, frame.Corner, out Point3d basePoint)) return;

                settings.Height = height;
                settings.HeightValue = heightValue;
                settings.Name = name;
                WardrobeSettingsStore.Save(ed, settings);

                string layerName = settings.LayerFor(height);
                string blockName = CadBlockHelper.GetUniqueBlockName(db, name);
                InsertAsBlock(db, blockName, layerName, wallStart, wallEnd, toFront, settings.Depth, height, heightValue, basePoint);
                if (blockName != name) ed.WriteMessage($"\n已有名为“{name}”的块，新块命名为“{blockName}”。");
                ed.WriteMessage($"\n衣柜已生成 | 衣柜名称：{blockName} | {height} {WardrobeSettings.HeightText(height)} | " +
                                $"长度:{wallStart.DistanceTo(wallEnd):0.##} | 深度:{settings.Depth:0.##} | 高度:{heightValue:0.##} | 图层:{layerName}");
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        /// <summary>
        /// 新建块定义并在 basePoint 插入：块内图元在 0 层（颜色见 WardrobeGeometry.Build），块参照在 layerName 上。
        /// 块内沿墙方向为 X、朝柜门方向为 Y，插入时按墙的方向旋转；带长度、宽度、高度三个属性。
        /// </summary>
        public static ObjectId InsertAsBlock(Database db, string blockName, string layerName,
            Point3d wallStart, Point3d wallEnd, Vector3d toFront, double depth, string height, double heightValue, Point3d basePoint)
        {
            var frame = new WardrobeBlockFrame(wallStart, wallEnd, toFront);
            double length = wallStart.DistanceTo(wallEnd);
            // 基点在块内的坐标，块内图元整体平移使它成为块原点
            Vector3d shift = Point3d.Origin - frame.ToBlock(basePoint);
            Matrix3d move = Matrix3d.Displacement(shift);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                ObjectId layerId = LayerPrompt.EnsureLayer(tr, db, layerName);
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
                var def = new BlockTableRecord { Name = blockName, Origin = Point3d.Origin };
                ObjectId defId = bt.Add(def);
                tr.AddNewlyCreatedDBObject(def, true);

                foreach (Entity ent in WardrobeGeometry.Build(Point3d.Origin, new Point3d(length, 0, 0), Vector3d.YAxis, depth, height))
                {
                    int color = ent.ColorIndex;
                    ent.SetDatabaseDefaults(db);
                    ent.Layer = "0";
                    ent.ColorIndex = color;
                    ent.Linetype = "ByLayer";
                    ent.LineWeight = LineWeight.ByLayer;
                    ent.TransformBy(move);
                    def.AppendEntity(ent);
                    tr.AddNewlyCreatedDBObject(ent, true);
                }

                // 属性不显示，用于查看和统计；放在柜体中心
                Point3d center = new Point3d(length / 2, depth / 2, 0) + shift;
                var values = new[]
                {
                    new KeyValuePair<string, double>("长度", length),
                    new KeyValuePair<string, double>("宽度", depth),
                    new KeyValuePair<string, double>("高度", heightValue)
                };
                foreach (var kv in values)
                {
                    var att = new AttributeDefinition(center, kv.Value.ToString("0.##"), kv.Key, kv.Key, db.Textstyle)
                    {
                        Height = WardrobeGeometry.AttributeHeight,
                        Invisible = true,
                        Layer = "0"
                    };
                    def.AppendEntity(att);
                    tr.AddNewlyCreatedDBObject(att, true);
                }

                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var br = new BlockReference(basePoint, defId) { Rotation = frame.Rotation };
                br.SetDatabaseDefaults(db);
                br.LayerId = layerId;
                ObjectId refId = space.AppendEntity(br);
                tr.AddNewlyCreatedDBObject(br, true);
                CadBlockHelper.AddAttributes(tr, br, def);
                tr.Commit();
                return refId;
            }
        }

        /// <summary>块基点，回车取靠墙侧的角点（块内原点）；取消返回 false</summary>
        private static bool PromptBasePoint(Editor ed, Point3d corner, out Point3d basePoint)
        {
            basePoint = corner;
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            var ppo = new PromptPointOptions("\n指定块基点 <靠墙侧角点>: ")
            {
                AllowNone = true,
                UseBasePoint = true,
                BasePoint = corner.TransformBy(ucs.Inverse()),
                UseDashedLine = true
            };
            PromptPointResult res = ed.GetPoint(ppo);
            if (res.Status == PromptStatus.None) return true;
            if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return false; }
            basePoint = res.Value.TransformBy(ucs);
            return true;
        }

        /// <summary>柜体高度尺寸（写入“高度”属性），回车沿用上次的值；取消返回 false</summary>
        private static bool PromptHeightValue(Editor ed, WardrobeSettings settings, out double value)
        {
            value = settings.HeightValue;
            var opt = new PromptDoubleOptions($"\n请输入柜体高度尺寸 <{settings.HeightValue:0.##}>: ")
            {
                AllowNone = true,
                AllowZero = false,
                AllowNegative = false
            };
            PromptDoubleResult res = ed.GetDouble(opt);
            if (res.Status == PromptStatus.OK) value = res.Value;
            else if (res.Status != PromptStatus.None) { ed.WriteMessage("\n已取消"); return false; }
            return true;
        }

        #region 选择靠墙侧

        /// <summary>指定靠墙侧起点和终点，或输入 D 点选直线或多段线的一段；返回 WCS 坐标，取消返回 false</summary>
        private static bool PromptWall(Editor ed, out Point3d start, out Point3d end)
        {
            start = end = Point3d.Origin;
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;

            var ppo = new PromptPointOptions("");
            ppo.SetMessageAndKeywords("\n指定起点 [选择线段(D)]: ", "D");
            PromptPointResult r1 = ed.GetPoint(ppo);
            if (r1.Status == PromptStatus.OK)
            {
                if (PromptEndPoint(ed, ucs, r1.Value, out start, out end)) return true;
                ed.WriteMessage("\n已取消");
                return false;
            }
            if (r1.Status != PromptStatus.Keyword) { ed.WriteMessage("\n已取消"); return false; }

            while (true)
            {
                var opt = new PromptEntityOptions("\n选择线段: ");
                opt.SetRejectMessage("\n请选择直线或多段线。");
                opt.AddAllowedClass(typeof(Line), true);
                opt.AddAllowedClass(typeof(Polyline), true);
                opt.AllowObjectOnLockedLayer = true;
                PromptEntityResult res = ed.GetEntity(opt);
                if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return false; }

                string error = GetPickedSegment(ed.Document.Database, res.ObjectId, res.PickedPoint.TransformBy(ucs), out start, out end);
                if (error == null) return true;
                ed.WriteMessage($"\n{error}");
            }
        }

        /// <summary>起点为 UCS 坐标，返回的两点为 WCS 坐标</summary>
        private static bool PromptEndPoint(Editor ed, Matrix3d ucs, Point3d startUcs, out Point3d start, out Point3d end)
        {
            start = end = Point3d.Origin;
            while (true)
            {
                var ppo = new PromptPointOptions("\n指定靠墙侧终点: ") { UseBasePoint = true, BasePoint = startUcs, UseDashedLine = true };
                PromptPointResult r2 = ed.GetPoint(ppo);
                if (r2.Status != PromptStatus.OK) return false;
                if (r2.Value.DistanceTo(startUcs) > WardrobeGeometry.Tol)
                {
                    start = startUcs.TransformBy(ucs);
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

        #region 预览、高度和名称

        /// <summary>预览并处理图层 T、默认深度 S，返回柜体朝向（墙指向柜门的单位向量），取消返回零向量</summary>
        private static Vector3d PlaceByMouse(Editor ed, Database db, WardrobeSettings settings, Point3d wallStart, Point3d wallEnd)
        {
            Vector3d dir = (wallEnd - wallStart).GetNormal();
            var jig = new WardrobeJig(wallStart, wallEnd, dir.RotateBy(Math.PI / 2, Vector3d.ZAxis), settings.Depth, settings.Height);
            try
            {
                while (true)
                {
                    jig.Message = $"\n请设置 [图层(T)/默认深度(S)] <深度 {settings.Depth:0.##}，图层 {settings.LayerPrefix}，单击或空格确定方向>: ";
                    PromptResult res = ed.Drag(jig);
                    if (res.Status == PromptStatus.OK || res.Status == PromptStatus.None) return jig.ToFront;
                    if (res.Status != PromptStatus.Keyword) { ed.WriteMessage("\n已取消"); return new Vector3d(); }

                    if (!EditSetting(ed, db, settings, res.StringResult)) { ed.WriteMessage("\n已取消"); return new Vector3d(); }
                    jig.SetDepth(settings.Depth);
                }
            }
            finally
            {
                jig.Clear();
            }
        }

        /// <summary>选择柜体高度，返回 LT/LN/NT/NN；取消返回 null</summary>
        private static string PromptHeight(Editor ed, WardrobeSettings settings)
        {
            var opt = new PromptKeywordOptions("");
            opt.SetMessageAndKeywords(
                $"\n请选择柜体高度 [落地到顶(LT)/落地不到顶(LN)/不落地到顶(NT)/不落地不到顶(NN)] <{settings.Height}>: ", "LT LN NT NN");
            opt.AllowNone = true;
            PromptResult res = ed.GetKeywords(opt);
            if (res.Status == PromptStatus.None) return settings.Height;
            if (res.Status == PromptStatus.OK) return res.StringResult;
            ed.WriteMessage("\n已取消");
            return null;
        }

        /// <summary>输入柜体名称（即块名），回车沿用上次的名称；取消返回 null</summary>
        private static string PromptName(Editor ed, WardrobeSettings settings)
        {
            while (true)
            {
                var opt = new PromptStringOptions($"\n请输入柜体名称 <{settings.Name}>: ") { AllowSpaces = true };
                PromptResult res = ed.GetString(opt);
                if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return null; }
                string name = res.StringResult.Trim();
                if (name.Length == 0) name = settings.Name;
                try
                {
                    SymbolUtilityServices.ValidateSymbolName(name, false);
                    return name;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    ed.WriteMessage($"\n柜体名称“{name}”含有块名不允许的字符（< > / \\ \" : ; ? * | , = ` 等），请重新输入。");
                }
            }
        }

        /// <summary>鼠标在墙的哪一侧，柜体就画在哪一侧；单击或空格确定</summary>
        private sealed class WardrobeJig : DrawJig
        {
            private readonly Point3d _start, _end;
            private readonly string _height;
            private double _depth;
            private List<Entity> _preview = new List<Entity>();
            private Point3d? _cursor;
            // 每次开始拖动后第一次采样必须返回 OK，否则不会画出预览
            private bool _redraw;

            public Vector3d ToFront { get; private set; }
            public string Message { get; set; } = "";

            /// <param name="height">预览用的柜体高度代号（上次选的），最终图形按实际选的高度生成</param>
            public WardrobeJig(Point3d start, Point3d end, Vector3d initialSide, double depth, string height)
            {
                _start = start;
                _end = end;
                _depth = depth;
                _height = height;
                ToFront = initialSide;
                Refresh();
            }

            public void SetDepth(double depth)
            {
                _depth = depth;
                Refresh();
            }

            private void Refresh()
            {
                Clear();
                _preview = WardrobeGeometry.Build(_start, _end, ToFront, _depth, _height);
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
                opt.SetMessageAndKeywords(Message, "T S");
                opt.UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted;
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

        // keyword 为 T（图层）或 S（默认深度）；用户按 Esc 时返回 false
        private static bool EditSetting(Editor ed, Database db, WardrobeSettings settings, string keyword)
        {
            bool ok = keyword == "S" ? PromptDepthSetting(ed, settings) : PromptLayerSetting(ed, db, settings);
            if (ok) WardrobeSettingsStore.Save(ed, settings);
            return ok;
        }

        private static bool PromptDepthSetting(Editor ed, WardrobeSettings settings)
        {
            // GetDistance 既可输入数值，也可点取两点取其距离
            var opt = new PromptDistanceOptions($"\n请输入柜体深度或指定两点 <当前柜体深度：{settings.Depth:0.##}>: ")
            {
                AllowNone = true,
                AllowZero = false,
                AllowNegative = false,
                UseDashedLine = true
            };
            PromptDoubleResult res = ed.GetDistance(opt);
            if (res.Status == PromptStatus.OK)
            {
                if (res.Value <= 2 * WardrobeGeometry.Inset) ed.WriteMessage($"\n柜体深度须大于 {2 * WardrobeGeometry.Inset}。");
                else settings.Depth = res.Value;
            }
            else if (res.Status != PromptStatus.None) return false;

            ed.WriteMessage($"\n默认柜体深度：{settings.Depth:0.##}");
            return true;
        }

        /// <summary>设置图层前缀，实际图层为“前缀-高度代号”；拾取图形时去掉其图层名末尾的高度代号</summary>
        private static bool PromptLayerSetting(Editor ed, Database db, WardrobeSettings settings)
        {
            LayerAnswer a = LayerPrompt.Ask(ed, db,
                $"\n请设置图层或选择图形 [输入名称(N)] <{settings.LayerPrefix}>: ", "N", settings.LayerPrefix);
            if (a.Cancelled) return false;
            if (a.LayerName == null) return true;

            settings.LayerPrefix = WardrobeSettings.StripHeight(a.LayerName);
            ed.WriteMessage($"\n默认图层：{settings.LayerPrefix}（生成时按柜体高度加 -LT/-LN/-NT/-NN）");
            return true;
        }

        #endregion
    }

    /// <summary>
    /// 块内坐标：原点为靠墙侧的一角，X 沿墙、Y 朝柜门（右手系，块参照不需要镜像）
    /// </summary>
    internal sealed class WardrobeBlockFrame
    {
        public Point3d Corner { get; }
        public double Rotation { get; }
        private readonly Matrix3d _toBlock;

        public WardrobeBlockFrame(Point3d wallStart, Point3d wallEnd, Vector3d toFront)
        {
            Vector3d u = (wallEnd - wallStart).GetNormal();
            bool frontOnLeft = u.CrossProduct(toFront).Z > 0;
            Corner = frontOnLeft ? wallStart : wallEnd;
            Rotation = Vector3d.XAxis.GetAngleTo(frontOnLeft ? u : -u, Vector3d.ZAxis);
            _toBlock = (Matrix3d.Displacement(Corner - Point3d.Origin) * Matrix3d.Rotation(Rotation, Vector3d.ZAxis, Point3d.Origin)).Inverse();
        }

        public Point3d ToBlock(Point3d world) => world.TransformBy(_toBlock);
    }

    /// <summary>衣柜的几何计算，只生成图元，不加入图纸</summary>
    public static class WardrobeGeometry
    {
        public const double Tol = 1e-6;
        /// <summary>内框比外框缩进的距离</summary>
        public const double Inset = 30;
        public const double CellLength = 400;
        public const short InnerColor = 1;
        public const short CrossColor = 251;
        public const double AttributeHeight = 100;

        /// <summary>
        /// 柜长对应的格数：小于 400 一格；400~800 两格；超过 800 按 柜长/400 取整等分
        /// </summary>
        public static int CellCount(double length)
        {
            if (length < CellLength) return 1;
            if (length <= 2 * CellLength) return 2;
            return (int)Math.Floor(length / CellLength);
        }

        /// <summary>
        /// 外框（闭合，随层）、内框（缩进 30）和分隔线（颜色 1），格内的线（颜色 251）按柜体高度代号区分：
        /// LT 每格两条对角线；LN 每格一条从左上到右下的斜线（上为柜门一侧）；NT 不画；NN 内框短边三等分，画两条贯通的长向线
        /// </summary>
        public static List<Entity> Build(Point3d wallStart, Point3d wallEnd, Vector3d toFront, double depth, string height)
        {
            Vector3d u = (wallEnd - wallStart).GetNormal();
            Vector3d v = toFront.GetNormal();
            double length = wallStart.DistanceTo(wallEnd);
            double elevation = wallStart.Z;
            Point3d At(double x, double y) => wallStart + u * x + v * y;

            var result = new List<Entity>
            {
                Colored(MakeRect(At(0, 0), At(length, 0), At(length, depth), At(0, depth), elevation), 256)
            };

            double x0 = Inset, x1 = length - Inset, y0 = Inset, y1 = depth - Inset;
            if (x1 - x0 < Tol || y1 - y0 < Tol) return result;
            result.Add(Colored(MakeRect(At(x0, y0), At(x1, y0), At(x1, y1), At(x0, y1), elevation), InnerColor));

            int cells = CellCount(length);
            double w = (x1 - x0) / cells;
            for (int c = 0; c < cells; c++)
            {
                double a = x0 + w * c, b = c == cells - 1 ? x1 : x0 + w * (c + 1);
                if (c > 0) result.Add(Colored(MakeLine(At(a, y0), At(a, y1), elevation), InnerColor));
                if (height == "LT")
                {
                    result.Add(Colored(MakeLine(At(a, y0), At(b, y1), elevation), CrossColor));
                    result.Add(Colored(MakeLine(At(a, y1), At(b, y0), elevation), CrossColor));
                }
                else if (height == "LN")
                {
                    result.Add(Colored(MakeLine(At(a, y1), At(b, y0), elevation), CrossColor));
                }
            }
            if (height == "NN")
            {
                for (int i = 1; i <= 2; i++)
                {
                    double y = y0 + (y1 - y0) * i / 3;
                    result.Add(Colored(MakeLine(At(x0, y), At(x1, y), elevation), CrossColor));
                }
            }
            return result;
        }

        private static Entity Colored(Entity ent, short color)
        {
            ent.ColorIndex = color;
            return ent;
        }

        private static Polyline MakeRect(Point3d p0, Point3d p1, Point3d p2, Point3d p3, double elevation)
        {
            var pl = new Polyline();
            Point3d[] pts = { p0, p1, p2, p3 };
            for (int i = 0; i < pts.Length; i++) pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            pl.Elevation = elevation;
            pl.Closed = true;
            return pl;
        }

        private static Line MakeLine(Point3d a, Point3d b, double elevation) =>
            new Line(new Point3d(a.X, a.Y, elevation), new Point3d(b.X, b.Y, elevation));
    }

    /// <summary>衣柜命令的设置</summary>
    [DataContract]
    public class WardrobeSettings
    {
        public const double DefaultDepth = 600;
        public const string DefaultLayerPrefix = "NEW-FF-固定家具";
        public const string DefaultName = "衣柜";
        public const double DefaultHeightValue = 2400;
        public static readonly string[] Heights = { "LT", "LN", "NT", "NN" };

        [DataMember(Order = 1)] public double Depth { get; set; }
        /// <summary>图层前缀，实际图层为“前缀-高度代号”</summary>
        [DataMember(Order = 2)] public string LayerPrefix { get; set; }
        /// <summary>上次选的柜体高度代号</summary>
        [DataMember(Order = 3)] public string Height { get; set; }
        /// <summary>上次输入的柜体名称</summary>
        [DataMember(Order = 4)] public string Name { get; set; }
        /// <summary>上次输入的柜体高度尺寸（“高度”属性）</summary>
        [DataMember(Order = 5)] public double HeightValue { get; set; }

        public WardrobeSettings() { SetDefaults(); }

        // DataContract 反序列化不调用构造函数，缺失字段靠这里补默认值
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context) { SetDefaults(); }

        private void SetDefaults()
        {
            Depth = DefaultDepth;
            LayerPrefix = DefaultLayerPrefix;
            Height = Heights[0];
            Name = DefaultName;
            HeightValue = DefaultHeightValue;
        }

        public string LayerFor(string height) => $"{LayerPrefix}-{height}";

        public static string HeightText(string height)
        {
            switch (height)
            {
                case "LT": return "落地到顶";
                case "LN": return "落地不到顶";
                case "NT": return "不落地到顶";
                default: return "不落地不到顶";
            }
        }

        /// <summary>去掉图层名末尾的 -LT/-LN/-NT/-NN</summary>
        public static string StripHeight(string layerName)
        {
            foreach (string h in Heights)
            {
                string suffix = "-" + h;
                if (layerName.Length > suffix.Length && layerName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return layerName.Substring(0, layerName.Length - suffix.Length);
            }
            return layerName;
        }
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
                            if (string.IsNullOrWhiteSpace(s.LayerPrefix)) s.LayerPrefix = WardrobeSettings.DefaultLayerPrefix;
                            if (!WardrobeSettings.Heights.Contains(s.Height)) s.Height = WardrobeSettings.Heights[0];
                            if (string.IsNullOrWhiteSpace(s.Name)) s.Name = WardrobeSettings.DefaultName;
                            if (s.HeightValue <= 0) s.HeightValue = WardrobeSettings.DefaultHeightValue;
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
