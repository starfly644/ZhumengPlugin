using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AutoCAD_CSharp_plug_in.Gallery.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels
{
    /// <summary>网格 / 列表中的一个图块，同时作为信息面板的编辑对象</summary>
    public class BlockItemViewModel : ViewModelBase
    {
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly Func<int, string> _categoryPath;
        private string _thumbFullPath;
        private ImageSource _thumbnail;
        private bool _thumbRequested;
        private bool _isFavorite;
        private bool _isDirty;

        public BlockItemViewModel(BlockItem model, string thumbFullPath, bool isFavorite, Func<int, string> categoryPath)
        {
            Model = model;
            _thumbFullPath = thumbFullPath;
            _isFavorite = isFavorite;
            _categoryPath = categoryPath;
        }

        public BlockItem Model { get; private set; }
        public string Id => Model.Id;

        public string Name
        {
            get => Model.Name;
            set { Model.Name = value; Changed(); }
        }

        public int CategoryId
        {
            get => Model.CategoryId;
            set { Model.CategoryId = value; Changed(); OnPropertyChanged(nameof(CategoryPath)); }
        }

        public string CategoryPath => _categoryPath(Model.CategoryId);

        public string LayerTemplate
        {
            get => Model.LayerTemplate;
            set { Model.LayerTemplate = value; Changed(); }
        }

        public string TagsText
        {
            get => Tag.Join(Model.Tags);
            set { Model.Tags = Tag.Parse(value); Changed(); }
        }

        public string Remark
        {
            get => Model.Remark;
            set { Model.Remark = value; Changed(); }
        }

        public double InsertScale
        {
            get => Model.InsertScale;
            set { Model.InsertScale = value > 0 ? value : 1.0; Changed(); }
        }

        public string Version
        {
            get => Model.Version;
            set { Model.Version = value; Changed(); }
        }

        public string SpecRef
        {
            get => Model.SpecRef;
            set { Model.SpecRef = value; Changed(); }
        }

        public bool ExplodeDefault
        {
            get => Model.ExplodeDefault;
            set { Model.ExplodeDefault = value; Changed(); }
        }

        public string Creator => Model.Creator;
        public string UpdatedText => Model.UpdatedAt == DateTime.MinValue ? "" : Model.UpdatedAt.ToString("yyyy-MM-dd HH:mm");

        public bool IsFavorite
        {
            get => _isFavorite;
            set => SetField(ref _isFavorite, value);
        }

        /// <summary>信息面板有未保存的修改</summary>
        public bool IsDirty
        {
            get => _isDirty;
            set => SetField(ref _isDirty, value);
        }

        private void Changed([System.Runtime.CompilerServices.CallerMemberName] string name = null)
        {
            OnPropertyChanged(name);
            IsDirty = true;
        }

        /// <summary>保存或重新读取后用新的模型替换，并刷新所有绑定</summary>
        public void Reset(BlockItem model, string thumbFullPath)
        {
            Model = model;
            _thumbFullPath = thumbFullPath;
            _isDirty = false;
            ReloadThumbnail();
            OnPropertyChanged(string.Empty);
        }

        // ---------------------------------------------------------------- 缩略图（后台解码）

        public ImageSource Thumbnail
        {
            get
            {
                if (!_thumbRequested)
                {
                    _thumbRequested = true;
                    LoadThumbnailAsync();
                }
                return _thumbnail;
            }
        }

        public void ReloadThumbnail()
        {
            _thumbRequested = false;
            _thumbnail = null;
            OnPropertyChanged(nameof(Thumbnail));
        }

        private void LoadThumbnailAsync()
        {
            string path = _thumbFullPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            Task.Run(() =>
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.DecodePixelWidth = 128;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }).ContinueWith(t =>
            {
                if (t.Status != TaskStatus.RanToCompletion) return;
                _dispatcher.BeginInvoke(new Action(() =>
                {
                    _thumbnail = t.Result;
                    OnPropertyChanged(nameof(Thumbnail));
                }));
            });
        }
    }
}
