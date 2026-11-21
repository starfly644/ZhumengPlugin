using System;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Cad
{
    /// <summary>
    /// 监听当前图纸的图层变化（增删改、切换文档、CLAYER 变化），合并成一次 Changed 事件。
    /// 事件在创建者的 Dispatcher 线程上触发。
    /// </summary>
    public sealed class LayerWatcher : IDisposable
    {
        private readonly DispatcherTimer _timer;
        private Database _db;

        public event EventHandler Changed;

        public LayerWatcher()
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += (s, e) =>
            {
                _timer.Stop();
                Changed?.Invoke(this, EventArgs.Empty);
            };

            DocumentCollection dm = AcApp.DocumentManager;
            dm.DocumentActivated += OnDocumentActivated;
            dm.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            AcApp.SystemVariableChanged += OnSystemVariableChanged;
            Attach(dm.MdiActiveDocument?.Database);
        }

        /// <summary>请求一次刷新（会与其他变化合并）</summary>
        public void Poke()
        {
            _timer.Stop();
            _timer.Start();
        }

        private void Attach(Database db)
        {
            if (_db == db) return;
            Detach();
            _db = db;
            if (_db == null) return;
            _db.ObjectAppended += OnObjectChanged;
            _db.ObjectModified += OnObjectChanged;
            _db.ObjectErased += OnObjectErased;
        }

        private void Detach()
        {
            if (_db == null) return;
            try
            {
                _db.ObjectAppended -= OnObjectChanged;
                _db.ObjectModified -= OnObjectChanged;
                _db.ObjectErased -= OnObjectErased;
            }
            catch (Exception)
            {
                // 数据库可能已随文档关闭而释放
            }
            _db = null;
        }

        private void OnObjectChanged(object sender, ObjectEventArgs e)
        {
            if (e.DBObject is LayerTableRecord) Poke();
        }

        private void OnObjectErased(object sender, ObjectErasedEventArgs e)
        {
            if (e.DBObject is LayerTableRecord) Poke();
        }

        private void OnDocumentActivated(object sender, DocumentCollectionEventArgs e)
        {
            Attach(e.Document?.Database);
            Poke();
        }

        private void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            if (e.Document?.Database == _db) Detach();
            Poke();
        }

        private void OnSystemVariableChanged(object sender, Autodesk.AutoCAD.ApplicationServices.SystemVariableChangedEventArgs e)
        {
            if (string.Equals(e.Name, "CLAYER", StringComparison.OrdinalIgnoreCase)) Poke();
        }

        public void Dispose()
        {
            _timer.Stop();
            DocumentCollection dm = AcApp.DocumentManager;
            dm.DocumentActivated -= OnDocumentActivated;
            dm.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
            AcApp.SystemVariableChanged -= OnSystemVariableChanged;
            Detach();
        }
    }
}
