using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCAD_CSharp_plug_in.Gallery.CadAdapter
{
    public static class CadSelectionHelper
    {
        /// <summary>选择对象（支持先选后执行），取消时返回 null</summary>
        public static ObjectId[] SelectEntities(Editor ed, string message)
        {
            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value.Count > 0)
            {
                ed.SetImpliedSelection(new ObjectId[0]);
                return implied.Value.GetObjectIds();
            }

            var opt = new PromptSelectionOptions { MessageForAdding = message };
            PromptSelectionResult res = ed.GetSelection(opt);
            return res.Status == PromptStatus.OK ? res.Value.GetObjectIds() : null;
        }

        /// <summary>取点并转换为 WCS，取消时返回 null</summary>
        public static Point3d? GetPointWcs(Editor ed, string message)
        {
            PromptPointResult res = ed.GetPoint(new PromptPointOptions(message));
            if (res.Status != PromptStatus.OK) return null;
            return res.Value.TransformBy(ed.CurrentUserCoordinateSystem);
        }

        /// <summary>命令行关键字选择，回车返回默认值，Esc 返回 null</summary>
        public static string GetKeyword(Editor ed, string message, string keywords, string defaultKeyword)
        {
            var opt = new PromptKeywordOptions("");
            opt.SetMessageAndKeywords(message, keywords);
            opt.AllowNone = true;
            PromptResult res = ed.GetKeywords(opt);
            if (res.Status == PromptStatus.OK) return res.StringResult;
            if (res.Status == PromptStatus.None) return defaultKeyword;
            return null;
        }
    }
}
