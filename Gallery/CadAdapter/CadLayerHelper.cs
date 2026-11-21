using System.Collections.Generic;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD_CSharp_plug_in.Gallery.CadAdapter
{
    public static class CadLayerHelper
    {
        public static bool IsValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            try
            {
                SymbolUtilityServices.ValidateSymbolName(name, false);
                return true;
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        /// <summary>图层不存在时按给定颜色 / 线型创建，返回图层 Id</summary>
        public static ObjectId EnsureLayer(Transaction tr, Database db, string name, short colorIndex = 7, string linetype = null)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name)) return lt[name];

            var layer = new LayerTableRecord
            {
                Name = name,
                Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex <= 0 || colorIndex > 255 ? (short)7 : colorIndex),
            };

            ObjectId ltId = EnsureLinetype(tr, db, linetype);
            if (!ltId.IsNull) layer.LinetypeObjectId = ltId;

            lt.UpgradeOpen();
            ObjectId id = lt.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            return id;
        }

        internal static ObjectId EnsureLinetype(Transaction tr, Database db, string linetype)
        {
            if (string.IsNullOrWhiteSpace(linetype)) return ObjectId.Null;

            var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (ltt.Has(linetype)) return ltt[linetype];

            try
            {
                db.LoadLineTypeFile(linetype, db.Measurement == MeasurementValue.English ? "acad.lin" : "acadiso.lin");
            }
            catch (System.Exception)
            {
                return ObjectId.Null;
            }
            return ltt.Has(linetype) ? ltt[linetype] : ObjectId.Null;
        }

        public static List<string> GetLayerNames(Database db)
        {
            var names = new List<string>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId id in lt)
                {
                    var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (!layer.IsDependent) names.Add(layer.Name);
                }
                tr.Commit();
            }
            names.Sort(System.StringComparer.OrdinalIgnoreCase);
            return names;
        }
    }
}
