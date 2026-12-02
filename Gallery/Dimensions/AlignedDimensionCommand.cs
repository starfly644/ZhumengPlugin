using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>DDX：对齐标注（点两点或选段，可连续）</summary>
    public class AlignedDimensionCommand
    {
        public void Run()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            while (true)
            {
                if (!DimFactory.Prepare(doc, out DimContext ctx)) return;

                PickResult pick = DimPicker.PickSegment(ed, db, ctx.Hint, out Point3d p1, out Point3d p2);
                if (pick == PickResult.Restart) continue;
                if (pick == PickResult.Cancel)
                {
                    ed.WriteMessage("\n已取消");
                    return;
                }

                Vector3d normal = ed.CurrentUserCoordinateSystem.CoordinateSystem3d.Zaxis;
                Vector3d axis = (p2 - p1).GetNormal();
                Point3d start = p1 + (p2 - p1) * 0.5 + normal.CrossProduct(axis) * ctx.Paper(DimSettingsStore.Current.AutoOffset);
                Point3d? dimLine = DimPlacement.DragPreview(ed, ctx, "\n指定尺寸线位置: ", start,
                    c => new Dimension[] { DimFactory.Aligned(p1, p2, c, normal) });
                if (dimLine == null)
                {
                    ed.WriteMessage("\n已取消");
                    return;
                }

                Point3d line = dimLine.Value;
                ObjectId firstId = DimFactory.CommitOne(ctx, DimFactory.Aligned(p1, p2, line, normal));
                if (firstId.IsNull) return;

                var chain = new List<Point3d> { p1, p2 };
                var chainIds = new List<ObjectId> { firstId };
                if (!DimChain.Continue(ed, ctx, ctx.Hint, chain, chainIds, axis,
                        (a, b) => DimFactory.Aligned(a, b, line, normal)))
                    return;
            }
        }
    }
}
