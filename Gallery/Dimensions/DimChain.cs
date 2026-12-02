using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>沿标注轴的点列：投影、排序、去重、生成相邻尺寸、连续标注交互</summary>
    public static class DimChain
    {
        public const double Tol = 1e-6;

        public static double Parameter(Point3d point, Point3d origin, Vector3d axis) => (point - origin).DotProduct(axis);

        /// <summary>把点投影到过 axisPoint、方向为 axis 的直线上</summary>
        public static Point3d Project(Point3d point, Point3d axisPoint, Vector3d axis)
        {
            Vector3d dir = axis.GetNormal();
            return axisPoint + dir * (point - axisPoint).DotProduct(dir);
        }

        public static Vector3d AxisDirection(double rotation, Vector3d normal) =>
            Vector3d.XAxis.RotateBy(rotation, normal).GetNormal();

        /// <summary>两点投影到过中点、方向为 rotation 的轴上，使脚点共线（排齐）</summary>
        public static void AlignFootPoints(Point3d a, Point3d b, double rotation, Vector3d normal,
            out Point3d x1, out Point3d x2)
        {
            Point3d mid = a + (b - a) * 0.5;
            Vector3d axis = AxisDirection(rotation, normal);
            x1 = Project(a, mid, axis);
            x2 = Project(b, mid, axis);
            if (x1.DistanceTo(x2) < Tol)
            {
                x1 = a;
                x2 = b;
            }
        }

        /// <summary>按轴向参数排序，相邻间距不大于 tol 的只留一个</summary>
        public static List<Point3d> SortUnique(IEnumerable<Point3d> points, Point3d origin, Vector3d axis, double tol)
        {
            var result = new List<Point3d>();
            double last = double.NegativeInfinity;
            foreach (Point3d p in points.OrderBy(p => Parameter(p, origin, axis)))
            {
                double t = Parameter(p, origin, axis);
                if (result.Count > 0 && t - last <= tol) continue;
                result.Add(p);
                last = t;
            }
            return result;
        }

        public static Point3d Farthest(List<Point3d> chain, Vector3d axis)
        {
            Point3d origin = chain[0];
            return chain.OrderByDescending(p => Parameter(p, origin, axis)).First();
        }

        /// <summary>相邻两点各生成一个尺寸</summary>
        public static IEnumerable<Dimension> Build(IList<Point3d> points, Func<Point3d, Point3d, Dimension> make)
        {
            for (int i = 0; i < points.Count - 1; i++) yield return make(points[i], points[i + 1]);
        }

        /// <summary>
        /// 连续标注。axis 为用户第一段的方向；新点比最远端更远时只追加一段，
        /// 落在已有点之间或反方向时，按轴向距离重排并在一个事务里重建本串。
        /// 回车返回 true，Esc 返回 false。
        /// </summary>
        public static bool Continue(Editor ed, DimContext ctx, string hint, List<Point3d> chain, List<ObjectId> chainIds,
            Vector3d axis, Func<Point3d, Point3d, Dimension> make)
        {
            while (true)
            {
                Point3d far = Farthest(chain, axis);
                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                var ppo = new PromptPointOptions($"\n指定下一尺寸界线原点（连续标注）<{hint}>: ")
                {
                    AllowNone = true,
                    UseBasePoint = true,
                    BasePoint = far.TransformBy(ucs.Inverse()),
                    UseDashedLine = true,
                };
                PromptPointResult npr = ed.GetPoint(ppo);
                if (npr.Status == PromptStatus.None) return true;
                if (npr.Status != PromptStatus.OK) return false;

                Point3d next = Project(npr.Value.TransformBy(ucs), chain[0], axis);
                if (chain.Any(p => p.DistanceTo(next) < Tol))
                {
                    ed.WriteMessage("\n与已有标注点重合，已忽略。");
                    continue;
                }

                double nextT = Parameter(next, chain[0], axis);
                double maxT = chain.Max(p => Parameter(p, chain[0], axis));
                if (nextT > maxT + Tol)
                {
                    List<ObjectId> added = DimFactory.Commit(ctx, new[] { make(far, next) });
                    if (added == null) return false;
                    chain.Add(next);
                    chainIds.AddRange(added);
                    continue;
                }

                Point3d origin = chain[0];
                List<Point3d> sorted = chain.Concat(new[] { next }).OrderBy(p => Parameter(p, origin, axis)).ToList();
                List<ObjectId> rebuilt = DimFactory.Commit(ctx, Build(sorted, make), chainIds);
                if (rebuilt == null) return false;
                chain.Clear();
                chain.AddRange(sorted);
                chainIds.Clear();
                chainIds.AddRange(rebuilt);
            }
        }
    }
}
