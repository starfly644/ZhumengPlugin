using System;
using System.IO;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryDb;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    /// <summary>图库服务的组装点（单例），命令和界面都从这里取服务</summary>
    public static class GalleryContext
    {
        private static bool _initialized;

        public static Config Config { get; private set; }
        public static IGalleryRepository Repository { get; private set; }
        public static BlockIndex Index { get; private set; }
        public static BlockStore Store { get; private set; }
        public static BlockPreviewGenerator Preview { get; private set; }
        public static BlockInsertService Insert { get; private set; }
        public static LayerTemplateService LayerTemplate { get; private set; }
        public static PurgeService Purge { get; private set; }

        /// <summary>图库内容（图块、分类、配置）发生变化时触发，面板据此刷新</summary>
        public static event EventHandler LibraryChanged;

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            Build(ConfigStore.Load());
        }

        public static void ApplyConfig(Config config)
        {
            ConfigStore.Save(config);
            Build(config);
            NotifyChanged();
        }

        public static void NotifyChanged() => LibraryChanged?.Invoke(null, EventArgs.Empty);

        private static void Build(Config config)
        {
            Directory.CreateDirectory(config.LibraryRoot);
            var repo = new SqliteGalleryRepository(Path.Combine(config.LibraryRoot, "gallery.db"));
            repo.Initialize();

            Config = config;
            Repository = repo;
            Index = new BlockIndex(repo);
            Preview = new BlockPreviewGenerator();
            Store = new BlockStore(repo, Index, config.LibraryRoot);
            Insert = new BlockInsertService(Store, Index, repo, () => Config);
            LayerTemplate = new LayerTemplateService();
            Purge = new PurgeService();
            _initialized = true;
        }
    }
}
