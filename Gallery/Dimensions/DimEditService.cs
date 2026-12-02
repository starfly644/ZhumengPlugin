using System;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>线性尺寸（转角 / 对齐）的几何：Axis 为测量方向（从 X1 指向 X2 一侧），尺寸线过 DimLine 且平行于 Axis</summary>
    public sealed class LinearInfo
    {
        public Dimension Dim { get; set; }
        public Point3d X1 { get; set; }
        public Point3d X2 { get; set; }
        public Point3d DimLine { get; set; }
        public Vector3d Axis { get; set; }
        public Vector3d Normal { get; set; }

        /// <summary>垂直于测量方向、在尺寸平面内</summary>
        public Vector3d Perp => Normal.CrossProduct(Axis).GetNormal();

        public double T1 => DimChain.Parameter(X1, X1, Axis);
        public double T2 => DimChain.Parameter(X2, X1, Axis);

        /// <summary>尺寸线上与测量范围中点对应的位置</summary>
        public Point3d DimLineMid
        {
            get
            {
                Point3d mid = X1 + (X2 - X1) * 0.5;
                return DimChain.Project(mid, DimLine, Axis);
            }
        }

        public void SetFeet(Point3d x1, Point3d x2)
        {
            if (Dim is RotatedDimension r)
            {
                r.XLine1Point = x1;
                r.XLine2Point = x2;
            }
            else if (Dim is AlignedDimension a)
            {
                a.XLine1Point = x1;
                a.XLine2Point = x2;
            }
            X1 = x1;
            X2 = x2;
        }

        public void SetDimLine(Point3d point)
        {
            if (Dim is RotatedDimension r) r.DimLinePoint = point;
            else if (Dim is AlignedDimension a) a.DimLinePoint = point;
            DimLine = point;
        }
    }

    /// <summary>编辑类标注命令公用</summary>
    public static class DimEditService
    {
        public const double AngleTol = 1e-3;

        public static bool TryGetLinear(Dimension dim, out LinearInfo info)
        {
            info = null;
            if (dim is RotatedDimension r)
            {
                Vector3d axis = DimChain.AxisDirection(r.Rotation, r.Normal);
                if ((r.XLine2Point - r.XLine1Point).DotProduct(axis) < 0) axis = axis.Negate();
                info = new LinearInfo
                {
                    Dim = dim, X1 = r.XLine1Point, X2 = r.XLine2Point, DimLine = r.DimLinePoint,
                    Axis = axis, Normal = r.Normal,
                };
                return true;
            }
            if (dim is AlignedDimension a)
            {
                Vector3d v = a.XLine2Point - a.XLine1Point;
                if (v.Length < DimChain.Tol) return false;
                info = new LinearInfo
                {
                    Dim = dim, X1 = a.XLine1Point, X2 = a.XLine2Point, DimLine = a.DimLinePoint,
                    Axis = v.GetNormal(), Normal = a.Normal,
                };
                return true;
            }
            return false;
        }

        public static bool IsParallel(LinearInfo a, LinearInfo b) => a.Axis.IsParallelTo(b.Axis, new Tolerance(AngleTol, AngleTol));

        /// <summary>平行且尺寸线在同一直线上</summary>
        public static bool IsCollinear(LinearInfo a, LinearInfo b, double tol)
        {
            if (!IsParallel(a, b)) return false;
            return Math.Abs((b.DimLine - a.DimLine).DotProduct(a.Perp)) <= tol;
        }

        /// <summary>锁定图层上的也打开</summary>
        public static Dimension OpenForWrite(Transaction tr, ObjectId id) =>
            (Dimension)tr.GetObject(id, OpenMode.ForWrite, false, true);

        /// <summary>加锁、开一个事务执行并提交；出错时弹框并回滚</summary>
        public static bool Run(Action<Transaction, Database> action) =>
            DialogHelper.Try(() =>
            {
                CadContext.RunLocked(doc =>
                {
                    using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        action(tr, doc.Database);
                        tr.Commit();
                    }
                });
            });

        /// <summary>按尺寸自身的精度 / 小数点 / 消零 / 前后缀格式化数值（单位已换算）</summary>
        public static string FormatValue(Dimension dim, double value)
        {
            int dec = Math.Max(0, Math.Min(8, dim.Dimdec));
            string s = value.ToString("F" + dec, CultureInfo.InvariantCulture);
            if ((dim.Dimzin & 8) != 0 && s.Contains("."))
                s = s.TrimEnd('0').TrimEnd('.');
            if ((dim.Dimzin & 4) != 0 && s.StartsWith("0.")) s = s.Substring(1);
            if (dim.Dimdsep != '.' && dim.Dimdsep != '\0') s = s.Replace('.', dim.Dimdsep);

            string post = dim.Dimpost ?? "";
            if (post.Contains("<>")) return post.Replace("<>", s);
            return s + post;
        }

        /// <summary>尺寸当前显示的测量文字（不含替代文字）</summary>
        public static string MeasurementText(Dimension dim)
        {
            try
            {
                string s = dim.FormatMeasurement(dim.Measurement, "");
                if (!string.IsNullOrEmpty(s)) return s;
            }
            catch (Exception)
            {
            }
            return FormatValue(dim, dim.Measurement * Math.Abs(dim.Dimlfac == 0 ? 1 : dim.Dimlfac));
        }
    }
}
