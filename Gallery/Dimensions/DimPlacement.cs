using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>一条转角尺寸放置后的几何：脚点已排齐，Axis 为从 X1 指向 X2 的方向</summary>
    public sealed class RotatedPlacement
    {
        public Point3d X1 { get; set; }
        public Point3d X2 { get; set; }
        public Point3d DimLine { get; set; }
        public double Rotation { get; set; }
        public Vector3d Normal { get; set; }
        public Vector3d Axis { get; set; }

        /// <summary>同一尺寸线上的另一段尺寸</summary>
        public RotatedDimension Create(Point3d a, Point3d b) => DimFactory.Rotated(a, b, DimLine, Rotation, Normal);
    }

    public static class DimPlacement
    {
        /// <summary>拖动放置转角尺寸（自动水平 / 垂直，H / V 锁定）；取消返回 false</summary>
        public static bool PlaceRotated(Editor ed, DimContext ctx, Point3d p1, Point3d p2, out RotatedPlacement placement)
        {
            placement = null;
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            Vector3d xAxis = ucs.CoordinateSystem3d.Xaxis;
            double ucsAngle = Math.Atan2(xAxis.Y, xAxis.X);

            var jig = new RotatedPlaceJig(p1, p2, ucs, ucsAngle, ctx.StyleId);
            try
            {
                PromptResult res;
                do res = ed.Drag(jig);
                while (res.Status == PromptStatus.Keyword);
                if (res.Status != PromptStatus.OK && res.Status != PromptStatus.None) return false;
            }
            finally
            {
                jig.DisposePreview();
            }

            Vector3d normal = ucs.CoordinateSystem3d.Zaxis;
            DimChain.AlignFootPoints(p1, p2, jig.Rotation, normal, out Point3d x1, out Point3d x2);
            Vector3d axis = DimChain.AxisDirection(jig.Rotation, normal);
            if ((x2 - x1).DotProduct(axis) < 0) axis = axis.Negate();
            placement = new RotatedPlacement
            {
                X1 = x1,
                X2 = x2,
                DimLine = jig.DimLinePoint,
                Rotation = jig.Rotation,
                Normal = normal,
                Axis = axis,
            };
            return true;
        }

        /// <summary>拖动预览一组尺寸，返回光标点（WCS）；取消返回 null</summary>
        public static Point3d? DragPreview(Editor ed, DimContext ctx, string prompt, Point3d start,
            Func<Point3d, IEnumerable<Dimension>> build)
        {
            var jig = new PreviewJig(ctx.StyleId, prompt, start, build);
            try
            {
                PromptResult res = ed.Drag(jig);
                if (res.Status != PromptStatus.OK) return null;
                return jig.Cursor;
            }
            finally
            {
                jig.DisposePreview();
            }
        }

        private static void ApplyStyle(Dimension dim, ObjectId styleId)
        {
            try
            {
                if (!styleId.IsNull) dim.DimensionStyle = styleId;
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>DD 用：自动水平 / 垂直，H / V 锁定</summary>
        private sealed class RotatedPlaceJig : DrawJig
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

            public RotatedPlaceJig(Point3d p1, Point3d p2, Matrix3d ucs, double ucsAngle, ObjectId styleId)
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

                Point3d pt = res.Value;
                if (!_first && pt.IsEqualTo(_cursor)) return SamplerStatus.NoChange;
                _first = false;
                _cursor = pt;
                UpdateGeometry(pt);
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                if (_preview != null) draw.Geometry.Draw(_preview);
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
                else horizontal = c.X >= Math.Min(a.X, b.X) && c.X <= Math.Max(a.X, b.X);

                Rotation = horizontal ? _ucsAngle : _ucsAngle + Math.PI / 2;
                Vector3d normal = _ucs.CoordinateSystem3d.Zaxis;
                DimChain.AlignFootPoints(_raw1, _raw2, Rotation, normal, out Point3d x1, out Point3d x2);
                DimLinePoint = cursorWcs;

                _preview?.Dispose();
                _preview = DimFactory.Rotated(x1, x2, DimLinePoint, Rotation, normal);
                ApplyStyle(_preview, _styleId);
            }
        }

        /// <summary>按光标位置重建一组尺寸并预览</summary>
        private sealed class PreviewJig : DrawJig
        {
            private readonly ObjectId _styleId;
            private readonly string _prompt;
            private readonly Func<Point3d, IEnumerable<Dimension>> _build;
            private List<Dimension> _preview = new List<Dimension>();
            private bool _first = true;

            public Point3d Cursor { get; private set; }

            public PreviewJig(ObjectId styleId, string prompt, Point3d start,
                Func<Point3d, IEnumerable<Dimension>> build)
            {
                _styleId = styleId;
                _prompt = prompt;
                _build = build;
                Update(start);
            }

            public void DisposePreview()
            {
                foreach (Dimension d in _preview) d.Dispose();
                _preview.Clear();
            }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                var opt = new JigPromptPointOptions(_prompt)
                {
                    UserInputControls = UserInputControls.Accept3dCoordinates,
                };
                PromptPointResult res = prompts.AcquirePoint(opt);
                if (res.Status != PromptStatus.OK) return SamplerStatus.Cancel;

                Point3d pt = res.Value;
                if (!_first && pt.IsEqualTo(Cursor)) return SamplerStatus.NoChange;
                _first = false;
                Update(pt);
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                foreach (Dimension d in _preview) draw.Geometry.Draw(d);
                return true;
            }

            private void Update(Point3d cursorWcs)
            {
                Cursor = cursorWcs;
                DisposePreview();
                _preview = _build(cursorWcs).ToList();
                foreach (Dimension d in _preview) ApplyStyle(d, _styleId);
            }
        }
    }
}
