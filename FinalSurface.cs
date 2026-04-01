using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using System.Collections.Generic;

// 注册命令类（只需1次）
[assembly: CommandClass(typeof(AutoCAD_CSharp_plug_in.FinalSurface))]

namespace AutoCAD_CSharp_plug_in
{
    public class FinalSurface
    {
        private static double _lastOffset = 10;
        private static string _lastLayer = "BS-完成面";

        [CommandMethod("awcm")]
        public void DrawFinalSurface()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            try
            {
                // 1. 偏移距离
                PromptDoubleOptions optDist = new PromptDoubleOptions($"\n输入偏移距离 <{_lastOffset}>: ");
                optDist.DefaultValue = _lastOffset;
                optDist.AllowNone = true;
                PromptDoubleResult resDist = ed.GetDouble(optDist);
                if (resDist.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return; }
                double offset = resDist.Value;
                _lastOffset = offset;

                // 2. 图层
                PromptStringOptions optLayer = new PromptStringOptions($"\n输入图层名称 <{_lastLayer}>: ");
                optLayer.DefaultValue = _lastLayer;
                PromptResult resLayer = ed.GetString(optLayer);
                if (resLayer.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return; }
                string layerName = string.IsNullOrWhiteSpace(resLayer.StringResult) ? _lastLayer : resLayer.StringResult.Trim();
                _lastLayer = layerName;

                // 取点（按空格/回车正常结束）
                List<Point3d> pts = new List<Point3d>();
                PromptPointOptions ppo = new PromptPointOptions("\n指定起点: ");
                ppo.AllowNone = true;

                while (true)
                {
                    PromptPointResult ppr = ed.GetPoint(ppo);
                    if (ppr.Status == PromptStatus.None || ppr.Status == PromptStatus.Cancel)
                        break;

                    if (ppr.Status == PromptStatus.OK)
                    {
                        pts.Add(ppr.Value);
                        ppo.Message = "\n指定下一点 (空格/回车结束): ";
                    }
                }

                if (pts.Count < 2)
                {
                    ed.WriteMessage("\n至少需要2个点！");
                    return;
                }

                // 方向输入 1=内 2=外
                PromptKeywordOptions keyOpt = new PromptKeywordOptions("\n指定偏移方向 [1=向内 2=向外] <1>: ");
                keyOpt.Keywords.Add("1");
                keyOpt.Keywords.Add("2");
                keyOpt.AllowNone = true;
                keyOpt.Keywords.Default = "1";
                PromptResult keyRes = ed.GetKeywords(keyOpt);
                if (keyRes.Status != PromptStatus.OK) return;
                bool inside = keyRes.StringResult == "1";

                // 绘图
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    EnsureLayerExists(tr, db, layerName);
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    // 创建原始多段线
                    Polyline pline = new Polyline();
                    pline.Closed = false;
                    pline.Layer = layerName;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        pline.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
                    }
                    ms.AppendEntity(pline);
                    tr.AddNewlyCreatedDBObject(pline, true);

                    // 偏移
                    double finalOffset = inside ? -offset : offset;
                    DBObjectCollection curves = pline.GetOffsetCurves(finalOffset);

                    // 加入偏移后的线
                    foreach (DBObject obj in curves)
                    {
                        if (obj is Polyline op)
                        {
                            op.Layer = layerName;
                            op.Closed = false;
                            ms.AppendEntity(op);
                            tr.AddNewlyCreatedDBObject(op, true);
                        }
                        else { obj.Dispose(); }
                    }

                    // ==============================================
                    // ✅ 删除偏移前的原始多段线
                    // ==============================================
                    pline.Erase();

                    tr.Commit();
                    ed.WriteMessage($"\n完成面创建成功 | 偏移:{offset} | 方向:{(inside ? "向内" : "向外")}");
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        private void EnsureLayerExists(Transaction tr, Database db, string layerName)
        {
            LayerTable lt = tr.GetObject(db.LayerTableId, OpenMode.ForRead) as LayerTable;
            if (!lt.Has(layerName))
            {
                tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
                LayerTableRecord layer = new LayerTableRecord();
                layer.Name = layerName;
                lt.Add(layer);
                tr.AddNewlyCreatedDBObject(layer, true);
            }
        }
    }
}