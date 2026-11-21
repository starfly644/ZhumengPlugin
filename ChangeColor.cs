using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

namespace AutoCAD_CSharp_plug_in
{
    public class ChangeColor
    {
        // ==========================================
        // 通用改色方法（所有命令共用，只写1次）
        // ==========================================
        internal static void SetEntityColor(int colorIndex)
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            // 选择对象
            PromptSelectionResult selRes = ed.GetSelection();
            if (selRes.Status != PromptStatus.OK) return;

            // 事务修改（AutoCAD 标准安全写法）
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                foreach (SelectedObject so in selRes.Value)
                {
                    Entity ent = tr.GetObject(so.ObjectId, OpenMode.ForWrite) as Entity;
                    if (ent != null)
                    {
                        ent.ColorIndex = colorIndex;
                    }
                }
                tr.Commit(); // 提交修改
            }

            ed.WriteMessage($"对象已改为颜色 {colorIndex}");
        }
    }
}