using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Dimensions;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>DD：水平 / 垂直线性标注（点两点或选对象，可连续）</summary>
    public class LinearDimension
    {
        private const double Tol = 1e-6;

        public void Run()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            while (true)
            {
                if (!PrepareStyle(doc, out ObjectId styleId, out double scale)) return;

                string layerName = ResolveLayerName(db);
                string hint = $"比例 {DrawingScaleService.Format(scale)}，图层 {layerName}";

                if (!PromptFirstSegment(ed, db, hint, out Point3d p1, out Point3d p2, out bool cancelled, out bool restart))
                {
                    if (restart) continue;
                    if (cancelled) ed.WriteMessage("\n已取消");
                    return;
                }

                if (!PlaceAndCommit(ed, db, styleId, layerName, p1, p2, out Point3d x1, out Point3d x2,
                                    out Point3d dimLine, out double rotation, out Vector3d normal, out ObjectId firstId))
                {
                    ed.WriteMessage("\n已取消");
                    return;
                }

                var chain = new List<Point3d> { x1, x2 };
                var chainIds = new List<ObjectId> { firstId };
                Vector3d axis = AxisDirection(rotation, normal);
                if ((x2 - x1).DotProduct(axis) < 0) axis = axis.Negate();
                if (!ContinueChain(ed, db, styleId, layerName, hint, chain, chainIds, dimLine, rotation, normal, axis))
                    return;
            }
        }

        private static bool PrepareStyle(Document doc, out ObjectId styleId, out double scale)
        {
            styleId = ObjectId.Null;
            double currentScale = DrawingScaleService.GetScale(doc.Database);
            scale = currentScale;
            DimSettings settings = DimSettingsStore.Current;
            if (!settings.ForceZhuMengStyle)
            {
                styleId = doc.Database.Dimstyle;
                return true;
            }

            ObjectId id = ObjectId.Null;
            if (!DialogHelper.Try(() =>
            {
                CadContext.RunLocked(d =>
                {
                    using (Transaction tr = d.Database.TransactionManager.StartTransaction())
                    {
                        id = DimStyleService.Ensure(tr, d.Database, settings, currentScale);
                        DimStyleService.SetCurrent(tr, d.Database, id);
                        tr.Commit();
                    }
                });
            })) return false;
            styleId = id;
            return !styleId.IsNull;
        }

        /// <summary>返回 false 表示结束或取消；restart=true 表示设置改完后重来</summary>
        private static bool PromptFirstSegment(Editor ed, Database db, string hint,
            out Point3d p1, out Point3d p2, out bool cancelled, out bool restart)
        {
            p1 = p2 = Point3d.Origin;
            cancelled = false;
            restart = false;
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;

            while (true)
            {
                ObjectId hovered = ObjectId.Null;
                Point3d hoverPick = Point3d.Origin;
                bool snapped = false;
                PointMonitorEventHandler monitor = (s, e) =>
                {
                    snapped = (e.Context.History & PointHistoryBits.ObjectSnapped) != 0;
                    hovered = ObjectId.Null;
                    try
                    {
                        FullSubentityPath[] paths = e.Context.GetPickedEntities();
                        if (paths != null && paths.Length > 0)
                        {
                            ObjectId[] ids = paths[0].GetObjectIds();
                            if (ids != null && ids.Length > 0) hovered = ids[ids.Length - 1];
                        }
                        hoverPick = e.Context.ComputedPoint;
                    }
                    catch (System.Exception)
                    {
                    }
                };

                ed.PointMonitor += monitor;
                PromptPointResult ppr;
                try
                {
                    var ppo = new PromptPointOptions("");
                    ppo.SetMessageAndKeywords(
                        $"\n指定第一个尺寸界线原点或选择对象 [{hint}] [比例(B)/设置(S)]: ", "B S");
                    ppo.AllowNone = true;
                    ppr = ed.GetPoint(ppo);
                }
                finally
                {
                    ed.PointMonitor -= monitor;
                }

                switch (ppr.Status)
                {
                    case PromptStatus.Keyword:
                        if (ppr.StringResult == "B")
                        {
                            PromptScale(ed, db);
                            restart = true;
                            return false;
                        }
                        if (ppr.StringResult == "S")
                        {
                            DimSettingsDialog.Edit();
                            restart = true;
                            return false;
                        }
                        continue;

                    case PromptStatus.None:
                        if (!PickEntitySegment(ed, db, out p1, out p2))
                        {
                            cancelled = true;
                            return false;
                        }
                        return true;

                    case PromptStatus.OK:
                        // 无捕捉且点中支持的图形 → 按选对象
                        if (!snapped && !hovered.IsNull)
                        {
                            string err = GetSegmentEnds(db, hovered, hoverPick, out p1, out p2);
                            if (err == null) return true;
                            // 点中了但不支持，退回按点处理
                        }

                        Point3d firstUcs = ppr.Value;
                        var ppo2 = new PromptPointOptions("\n指定第二个尺寸界线原点: ")
                        {
                            UseBasePoint = true,
                            BasePoint = firstUcs,
                            UseDashedLine = true,
                        };
                        PromptPointResult ppr2 = ed.GetPoint(ppo2);
                        if (ppr2.Status != PromptStatus.OK) { cancelled = true; return false; }
                        if (ppr2.Value.DistanceTo(firstUcs) < Tol)
                        {
                            ed.WriteMessage("\n两点不能重合。");
                            continue;
                        }
                        p1 = firstUcs.TransformBy(ucs);
                        p2 = ppr2.Value.TransformBy(ucs);
                        return true;

                    default:
                        cancelled = true;
                        return false;
                }
            }
        }

        private static bool PromptScale(Editor ed, Database db)
        {
            double current = DrawingScaleService.GetScale(db);
            string mode = DrawingScaleService.IsFollowAnnotation() ? "跟随注释比例" : "手动";
            var opt = new PromptStringOptions(
                $"\n输入比例 <{DrawingScaleService.Format(current)}，{mode}> [跟随注释比例(A)/从标注读取(D)]: ")
            {
                AllowSpaces = false,
            };
            PromptResult res = ed.GetString(opt);
            if (res.Status != PromptStatus.OK) return false;

            string input = (res.StringResult ?? "").Trim();
            if (input.Length == 0) return true;

            if (string.Equals(input, "A", StringComparison.OrdinalIgnoreCase))
            {
                DrawingScaleService.SetFollowAnnotation();
                DrawingScaleService.ApplyStyle(CadContext.ActiveDocument, DrawingScaleService.GetScale(db), askUpdate: true);
                return true;
            }
            if (string.Equals(input, "D", StringComparison.OrdinalIgnoreCase))
            {
                if (!DimStyleService.TryReadFromDimension(ed, db, out double scale, out string styleName)) return false;
                DrawingScaleService.SetManual(scale);
                DrawingScaleService.ApplyStyle(CadContext.ActiveDocument, scale, askUpdate: true);
                ed.WriteMessage($"\n[标注] 已从“{styleName}”读取 {DrawingScaleService.Format(scale)}");
                return true;
            }
            if (input.StartsWith("1:", StringComparison.OrdinalIgnoreCase)) input = input.Substring(2);
            if (!double.TryParse(input, out double value) || value < 0.01)
            {
                ed.WriteMessage("\n比例无效。");
                return false;
            }
            DrawingScaleService.SetManual(value);
            DrawingScaleService.ApplyStyle(CadContext.ActiveDocument, DrawingScaleService.Normalize(value), askUpdate: true);
            return true;
        }

        private static bool PickEntitySegment(Editor ed, Database db, out Point3d p1, out Point3d p2)
        {
            p1 = p2 = Point3d.Origin;
            while (true)
            {
                var opt = new PromptEntityOptions("\n选择直线、多段线或圆弧: ");
                opt.SetRejectMessage("\n请选择直线、多段线或圆弧。");
                opt.AddAllowedClass(typeof(Line), true);
                opt.AddAllowedClass(typeof(Polyline), true);
                opt.AddAllowedClass(typeof(Arc), true);
                opt.AllowObjectOnLockedLayer = true;
                PromptEntityResult res = ed.GetEntity(opt);
                if (res.Status != PromptStatus.OK) return false;

                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                string err = GetSegmentEnds(db, res.ObjectId, res.PickedPoint.TransformBy(ucs), out p1, out p2);
                if (err == null) return true;
                ed.WriteMessage("\n" + err);
            }
        }

        private static string GetSegmentEnds(Database db, ObjectId id, Point3d pickedWcs, out Point3d start, out Point3d end)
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
                else if (obj is Arc arc)
                {
                    start = arc.StartPoint;
                    end = arc.EndPoint;
                }
                else if (obj is Polyline pl)
                {
                    Point3d onCurve = pl.GetClosestPointTo(pickedWcs, false);
                    double param = pl.GetParameterAtPoint(onCurve);
                    int segCount = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                    int index = Math.Min(Math.Max((int)Math.Floor(param), 0), Math.Max(segCount - 1, 0));
                    SegmentType type = pl.GetSegmentType(index);
                    if (type == SegmentType.Line)
                    {
                        LineSegment3d seg = pl.GetLineSegmentAt(index);
                        start = seg.StartPoint;
                        end = seg.EndPoint;
                    }
                    else if (type == SegmentType.Arc)
                    {
                        CircularArc3d seg = pl.GetArcSegmentAt(index);
                        start = seg.StartPoint;
                        end = seg.EndPoint;
                    }
                    else return "点中的不是直线段或圆弧段。";
                }
                else return "请选择直线、多段线或圆弧。";
                tr.Commit();
            }
            return start.DistanceTo(end) > Tol ? null : "所选线段长度为 0。";
        }

        /// <summary>
        /// 连续标注。新点比当前最远端更远时只追加一段；
        /// 落在已有点之间或反方向时，按轴向距离重排并重建本串。
        /// 返回 false 表示用户取消（Esc）。
        /// </summary>
        private static bool ContinueChain(Editor ed, Database db, ObjectId styleId, string layerName, string hint,
            List<Point3d> chain, List<ObjectId> chainIds, Point3d dimLine, double rotation, Vector3d normal, Vector3d axis)
        {
            while (true)
            {
                Point3d far = Farthest(chain, axis);
                var ppo = new PromptPointOptions($"\n指定下一尺寸界线原点（连续标注）<{hint}>: ")
                {
                    AllowNone = true,
                    UseBasePoint = true,
                    BasePoint = far.TransformBy(ed.CurrentUserCoordinateSystem.Inverse()),
                    UseDashedLine = true,
                };
                PromptPointResult npr = ed.GetPoint(ppo);
                if (npr.Status == PromptStatus.None) return true;
                if (npr.Status != PromptStatus.OK) return false;

                Point3d raw = npr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                Point3d next = ProjectOntoAxis(raw, chain[0], rotation, normal);
                if (chain.Any(p => p.DistanceTo(next) < Tol))
                {
                    ed.WriteMessage("\n与已有标注点重合，已忽略。");
                    continue;
                }

                double nextT = Parameter(next, chain[0], axis);
                double maxT = chain.Max(p => Parameter(p, chain[0], axis));
                if (nextT > maxT + Tol)
                {
                    ObjectId id = CommitDimension(db, styleId, layerName, far, next, dimLine, rotation, normal);
                    if (id.IsNull) return false;
                    chain.Add(next);
                    chainIds.Add(id);
                    continue;
                }

                Point3d origin = chain[0];
                chain.Add(next);
                chain.Sort((a, b) => Parameter(a, origin, axis).CompareTo(Parameter(b, origin, axis)));
                EraseDimensions(chainIds);
                chainIds.Clear();
                for (int i = 0; i < chain.Count - 1; i++)
                {
                    ObjectId id = CommitDimension(db, styleId, layerName, chain[i], chain[i + 1], dimLine, rotation, normal);
                    if (id.IsNull) return false;
                    chainIds.Add(id);
                }
            }
        }

        private static double Parameter(Point3d point, Point3d origin, Vector3d axis) => (point - origin).DotProduct(axis);

        private static Point3d Farthest(List<Point3d> chain, Vector3d axis)
        {
            Point3d origin = chain[0];
            Point3d far = chain[0];
            double max = double.MinValue;
            foreach (Point3d p in chain)
            {
                double t = Parameter(p, origin, axis);
                if (t > max)
                {
                    max = t;
                    far = p;
                }
            }
            return far;
        }

        private static Vector3d AxisDirection(double rotation, Vector3d normal) =>
            Vector3d.XAxis.RotateBy(rotation, normal).GetNormal();

        private static void EraseDimensions(IEnumerable<ObjectId> ids)
        {
            List<ObjectId> list = ids.Where(id => !id.IsNull).ToList();
            if (list.Count == 0) return;
            CadContext.RunLocked(doc =>
            {
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId id in list)
                    {
                        if (id.IsErased || id.Database != doc.Database) continue;
                        tr.GetObject(id, OpenMode.ForWrite).Erase();
                    }
                    tr.Commit();
                }
            });
        }

        private static bool PlaceAndCommit(Editor ed, Database db, ObjectId styleId, string layerName,
            Point3d p1, Point3d p2,
            out Point3d x1, out Point3d x2, out Point3d dimLine, out double rotation, out Vector3d normal, out ObjectId dimId)
        {
            x1 = x2 = dimLine = Point3d.Origin;
            rotation = 0;
            normal = Vector3d.ZAxis;
            dimId = ObjectId.Null;

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            normal = ucs.CoordinateSystem3d.Zaxis;
            Vector3d xAxis = ucs.CoordinateSystem3d.Xaxis;
            double ucsAngle = Math.Atan2(xAxis.Y, xAxis.X);

            var jig = new DimPlaceJig(p1, p2, ucs, ucsAngle, styleId);
            PromptResult res;
            do res = ed.Drag(jig);
            while (res.Status == PromptStatus.Keyword);
            if (res.Status != PromptStatus.OK && res.Status != PromptStatus.None)
            {
                jig.DisposePreview();
                return false;
            }

            rotation = jig.Rotation;
            AlignFootPoints(p1, p2, rotation, normal, out x1, out x2);
            dimLine = jig.DimLinePoint;
            jig.DisposePreview();

            dimId = CommitDimension(db, styleId, layerName, x1, x2, dimLine, rotation, normal);
            return !dimId.IsNull;
        }

        private static void AlignFootPoints(Point3d a, Point3d b, double rotation, Vector3d normal,
            out Point3d x1, out Point3d x2)
        {
            Vector3d mid = (a.GetAsVector() + b.GetAsVector()) * 0.5;
            Point3d origin = Point3d.Origin + mid;
            // 投影到过中点、平行于标注方向的轴上，使两脚点共线（排齐）
            x1 = ProjectOntoAxis(a, origin, rotation, normal);
            x2 = ProjectOntoAxis(b, origin, rotation, normal);
            if (x1.DistanceTo(x2) < Tol)
            {
                x1 = a;
                x2 = b;
            }
        }

        /// <summary>把点投影到过 axisPoint、方向为 rotation（绕 normal）的轴上</summary>
        private static Point3d ProjectOntoAxis(Point3d point, Point3d axisPoint, double rotation, Vector3d normal)
        {
            Vector3d dir = Vector3d.XAxis.RotateBy(rotation, normal).GetNormal();
            Vector3d v = point - axisPoint;
            return axisPoint + dir * v.DotProduct(dir);
        }

        private static ObjectId CommitDimension(Database db, ObjectId styleId, string layerName,
            Point3d x1, Point3d x2, Point3d dimLine, double rotation, Vector3d normal)
        {
            ObjectId id = ObjectId.Null;
            DialogHelper.Try(() =>
            {
                CadContext.RunLocked(doc =>
                {
                    using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        ObjectId layerId = EnsureDimLayer(tr, doc.Database, layerName);
                        var dim = new RotatedDimension
                        {
                            XLine1Point = x1,
                            XLine2Point = x2,
                            DimLinePoint = dimLine,
                            Rotation = rotation,
                            Normal = normal,
                        };
                        dim.SetDatabaseDefaults(doc.Database);
                        if (!styleId.IsNull) dim.DimensionStyle = styleId;
                        dim.LayerId = layerId;

                        var space = (BlockTableRecord)tr.GetObject(doc.Database.CurrentSpaceId, OpenMode.ForWrite);
                        id = space.AppendEntity(dim);
                        tr.AddNewlyCreatedDBObject(dim, true);
                        tr.Commit();
                    }
                });
            });
            return id;
        }

        private static string ResolveLayerName(Database db)
        {
            DimSettings settings = DimSettingsStore.Current;
            string currentName;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                currentName = ((LayerTableRecord)tr.GetObject(db.Clayer, OpenMode.ForRead)).Name;
                tr.Commit();
            }

            if (IsBzLayer(currentName)) return currentName;
            if (!string.IsNullOrWhiteSpace(settings.LayerName)) return settings.LayerName.Trim();

            LayerSpec firstBz = LayerStandardStore.Current.Layers
                .Find(l => LayerNameParts.TryParse(l.Name, out LayerNameParts p) && LayerNameParts.SameText(p.Group, "BZ"));
            return firstBz?.Name ?? "LAY-BZ-外框";
        }

        private static bool IsBzLayer(string name) =>
            LayerNameParts.TryParse(name, out LayerNameParts p) && LayerNameParts.SameText(p.Group, "BZ");

        private static ObjectId EnsureDimLayer(Transaction tr, Database db, string layerName)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return db.Clayer;
            LayerSpec spec = LayerStandardStore.Current.Find(layerName);
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return lt[layerName];

            if (spec != null)
            {
                ObjectId id = CadLayerHelper.EnsureLayer(tr, db, layerName, spec.ColorIndex, spec.Linetype);
                var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                LayerService.ApplySpec(tr, db, layer, spec);
                return id;
            }
            return LayerPrompt.EnsureLayer(tr, db, layerName);
        }

        /// <summary>拖动放置尺寸线；自动水平 / 垂直，H / V 锁定</summary>
        private sealed class DimPlaceJig : DrawJig
        {
            private readonly Point3d _raw1, _raw2;
            private readonly Matrix3d _ucs;
            private readonly double _ucsAngle;
            private readonly ObjectId _styleId;
            private Point3d _cursor;
            private bool? _lockHorizontal;
            private RotatedDimension _preview;
            private bool _first = true;

            public double Rotation { get; private set; }
            public Point3d DimLinePoint { get; private set; }

            public DimPlaceJig(Point3d p1, Point3d p2, Matrix3d ucs, double ucsAngle, ObjectId styleId)
            {
                _raw1 = p1;
                _raw2 = p2;
                _ucs = ucs;
                _ucsAngle = ucsAngle;
                _styleId = styleId;
                _cursor = p1 + (p2 - p1) * 0.5 + ucs.CoordinateSystem3d.Yaxis * 100;
                UpdateGeometry(_cursor);
            }

            public void DisposePreview()
            {
                _preview?.Dispose();
                _preview = null;
            }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                var opt = new JigPromptPointOptions("\n指定尺寸线位置 [水平(H)/垂直(V)]: ")
                {
                    UserInputControls = UserInputControls.Accept3dCoordinates
                                      | UserInputControls.NullResponseAccepted,
                };
                opt.Keywords.Add("H");
                opt.Keywords.Add("V");

                PromptPointResult res = prompts.AcquirePoint(opt);
                if (res.Status == PromptStatus.Keyword)
                {
                    if (res.StringResult == "H") _lockHorizontal = true;
                    else if (res.StringResult == "V") _lockHorizontal = false;
                    UpdateGeometry(_cursor);
                    return SamplerStatus.OK;
                }
                if (res.Status == PromptStatus.None) return SamplerStatus.NoChange;
                if (res.Status != PromptStatus.OK) return SamplerStatus.Cancel;

                Point3d pt = res.Value.TransformBy(_ucs);
                if (!_first && pt.IsEqualTo(_cursor)) return SamplerStatus.NoChange;
                _first = false;
                _cursor = pt;
                UpdateGeometry(pt);
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(Autodesk.AutoCAD.GraphicsInterface.WorldDraw draw)
            {
                if (_preview == null) return true;
                draw.Geometry.Draw(_preview);
                return true;
            }

            private void UpdateGeometry(Point3d cursorWcs)
            {
                Matrix3d toUcs = _ucs.Inverse();
                Point3d a = _raw1.TransformBy(toUcs);
                Point3d b = _raw2.TransformBy(toUcs);
                Point3d c = cursorWcs.TransformBy(toUcs);

                bool horizontal;
                if (_lockHorizontal.HasValue) horizontal = _lockHorizontal.Value;
                else
                {
                    double minX = Math.Min(a.X, b.X);
                    double maxX = Math.Max(a.X, b.X);
                    horizontal = c.X >= minX && c.X <= maxX;
                }

                Rotation = horizontal ? _ucsAngle : _ucsAngle + Math.PI / 2;
                AlignFootPoints(_raw1, _raw2, Rotation, _ucs.CoordinateSystem3d.Zaxis, out Point3d x1, out Point3d x2);
                DimLinePoint = cursorWcs;

                _preview?.Dispose();
                _preview = new RotatedDimension
                {
                    XLine1Point = x1,
                    XLine2Point = x2,
                    DimLinePoint = DimLinePoint,
                    Rotation = Rotation,
                    Normal = _ucs.CoordinateSystem3d.Zaxis,
                };
                try
                {
                    if (!_styleId.IsNull) _preview.DimensionStyle = _styleId;
                }
                catch (System.Exception)
                {
                }
            }
        }
    }
}
