using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Dimensions;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>DD：水平 / 垂直线性标注（点两点或选对象，可连续）</summary>
    public class LinearDimension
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

                if (!DimPlacement.PlaceRotated(ed, ctx, p1, p2, out RotatedPlacement placement))
                {
                    ed.WriteMessage("\n已取消");
                    return;
                }

                ObjectId firstId = DimFactory.CommitOne(ctx, placement.Create(placement.X1, placement.X2));
                if (firstId.IsNull) return;

                var chain = new List<Point3d> { placement.X1, placement.X2 };
                var chainIds = new List<ObjectId> { firstId };
                if (!DimChain.Continue(ed, ctx, ctx.Hint, chain, chainIds, placement.Axis, placement.Create))
                    return;
            }
        }
    }
}
