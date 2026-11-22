using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>图层提示的结果；LayerName、UseCurrent、Keyword 都为空表示用户回车取默认值</summary>
    internal sealed class LayerAnswer
    {
        public bool Cancelled { get; set; }
        /// <summary>拾取图形或输入名称得到的图层名</summary>
        public string LayerName { get; set; }
        /// <summary>选了“当前图层(C)”</summary>
        public bool UseCurrent { get; set; }
        /// <summary>调用方自定义的其他关键字</summary>
        public string Keyword { get; set; }
    }

    /// <summary>“选择图形取其图层 / 输入名称(N) / 当前图层(C)”这一套命令行提示</summary>
    internal static class LayerPrompt
    {
        /// <param name="message">完整提示文字，须包含 [..(N)/..(C)] 等关键字说明</param>
        /// <param name="keywords">关键字列表，N 和 C 由这里处理，其他的通过 Keyword 返回</param>
        /// <param name="nameDefault">输入名称时显示的默认值，可为 null</param>
        public static LayerAnswer Ask(Editor ed, Database db, string message, string keywords, string nameDefault = null)
        {
            var opt = new PromptEntityOptions("");
            opt.SetMessageAndKeywords(message, keywords);
            opt.AllowNone = true;
            opt.AllowObjectOnLockedLayer = true;

            PromptEntityResult res = ed.GetEntity(opt);
            var answer = new LayerAnswer();
            switch (res.Status)
            {
                case PromptStatus.OK:
                    using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                    {
                        answer.LayerName = ((Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead)).Layer;
                        tr.Commit();
                    }
                    break;
                case PromptStatus.Keyword:
                    if (res.StringResult == "C") answer.UseCurrent = true;
                    else if (res.StringResult == "N")
                    {
                        if (!PromptName(ed, nameDefault, out string name)) answer.Cancelled = true;
                        else answer.LayerName = name;
                    }
                    else answer.Keyword = res.StringResult;
                    break;
                case PromptStatus.None:
                    break;
                default:
                    answer.Cancelled = true;
                    break;
            }
            return answer;
        }

        /// <summary>输入图层名并校验；用户按 Esc 时返回 false，名称为空或非法时 name 为 null</summary>
        public static bool PromptName(Editor ed, string nameDefault, out string name)
        {
            name = null;
            string msg = string.IsNullOrWhiteSpace(nameDefault) ? "\n输入图层名称: " : $"\n输入图层名称 <{nameDefault}>: ";
            PromptResult res = ed.GetString(new PromptStringOptions(msg) { AllowSpaces = true });
            if (res.Status != PromptStatus.OK) return false;

            string input = res.StringResult.Trim();
            if (input.Length == 0) return true;
            try
            {
                SymbolUtilityServices.ValidateSymbolName(input, false);
            }
            catch (System.Exception)
            {
                ed.WriteMessage($"\n图层名 \"{input}\" 包含非法字符。");
                return true;
            }
            name = input;
            return true;
        }

        /// <summary>返回图层 Id，不存在时创建</summary>
        public static ObjectId EnsureLayer(Transaction tr, Database db, string layerName)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return lt[layerName];

            lt.UpgradeOpen();
            var layer = new LayerTableRecord { Name = layerName };
            ObjectId id = lt.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            return id;
        }
    }
}
