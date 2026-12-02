using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>DDB：基线标注。第一条尺寸的第一条尺寸界线为基线，后续尺寸逐层外移</summary>
    public class BaselineDimensionCommand
    {
        public void Run()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            DimContext ctx;
            Point3d p1, p2;
            while (true)
            {
                if (!DimFactory.Prepare(doc, out ctx)) return;
                PickResult pick = DimPicker.PickSegment(ed, db, ctx.Hint, out p1, out p2);
                if (pick == PickResult.Restart) continue;
                if (pick == PickResult.Cancel)
                {
                    ed.WriteMessage("\n已取消");
                    return;
                }
                break;
            }

            if (!DimPlacement.PlaceRotated(ed, ctx, p1, p2, out RotatedPlacement first))
            {
                ed.WriteMessage("\n已取消");
                return;
            }
            if (DimFactory.CommitOne(ctx, first.Create(first.X1, first.X2)).IsNull) return;

            Vector3d axis = first.Axis;
            Point3d footOrigin = first.X1;
            Vector3d outward = first.DimLine - DimChain.Project(first.DimLine, footOrigin, axis);
            outward = outward.Length > DimChain.Tol ? outward.GetNormal() : first.Normal.CrossProduct(axis).GetNormal();
            double spacing = ctx.Paper(DimSettingsStore.Current.BaselineSpacing);

            Point3d basePoint = first.X1;
            int level = 1;
            while (true)
            {
                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                var ppo = new PromptPointOptions("");
                ppo.SetMessageAndKeywords("\n指定下一尺寸界线原点（基线标注）[重选基线(B)]: ", "B");
                ppo.AllowNone = true;
                ppo.UseBasePoint = true;
                ppo.BasePoint = basePoint.TransformBy(ucs.Inverse());
                ppo.UseDashedLine = true;
                PromptPointResult res = ed.GetPoint(ppo);
                if (res.Status == PromptStatus.None) return;
                if (res.Status == PromptStatus.Keyword)
                {
                    PromptPointResult br = ed.GetPoint(new PromptPointOptions("\n指定基准尺寸界线原点: "));
                    if (br.Status != PromptStatus.OK) return;
                    basePoint = DimChain.Project(br.Value.TransformBy(ucs), footOrigin, axis);
                    continue;
                }
                if (res.Status != PromptStatus.OK) return;

                Point3d next = DimChain.Project(res.Value.TransformBy(ucs), footOrigin, axis);
                if (next.DistanceTo(basePoint) < DimChain.Tol)
                {
                    ed.WriteMessage("\n与基线重合，已忽略。");
                    continue;
                }

                Point3d dimLine = first.DimLine + outward * (spacing * level);
                if (DimFactory.CommitOne(ctx, DimFactory.Rotated(basePoint, next, dimLine, first.Rotation, first.Normal)).IsNull)
                    return;
                level++;
            }
        }
    }
}
