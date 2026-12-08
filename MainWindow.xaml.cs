using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace MyWinUIApp
{
    public sealed class ImageItem: INotifyPropertyChanged
    {
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;

        private bool _isSelected;

        public bool IsSelected

        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public ImageSource? Thumbnail {
            get => field;
            set {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                }
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public sealed partial class MainWindow : Window
    {
        public ObservableCollection<ImageItem> Images { get; } = new();
        private static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

        public MainWindow()
        {
            this.InitializeComponent();
            ThumbnailGridView.ItemsSource = Images;

            ImageGrid.
        }

        private async void PickFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");

            var hwnd = WindowNative.GetWindowHandle(this);
            InitializeWithWindow.Initialize(picker, hwnd);

            StorageFolder? folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;

            FolderPathTextBlock.Text = folder.Path;
            await LoadImagesAsync(folder.Path, IncludeSubfoldersCheckBox.IsChecked == true);
        }

        private async void DeleteFileButton_Click(object sender, RoutedEventArgs e)
        {
            await DeleteSelectedImagesAsync();
        }

        private async Task LoadImagesAsync(string rootPath, bool includeSubfolders)
        {
            Images.Clear();

            var searchOption = includeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var filePaths = Directory.EnumerateFiles(rootPath, "*.*", searchOption)
                .Where(p => Extensions.Contains(Path.GetExtension(p).ToLowerInvariant()))
                .ToList();
            var cnt = 0;

            foreach (var path in filePaths)
            {
                var item = new ImageItem
                {
                    FilePath = path,
                    FileName = Path.GetFileName(path)
                };
                Images.Add(item);

                // サムネイルを非同期生成して反映
                _ = PopulateThumbnailAsync(item);
                cnt++;
            }

            Log.trc($"{cnt}");
        }

        private static async Task PopulateThumbnailAsync(ImageItem item)
        {
            var cnt = 0;
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(item.FilePath);
                using StorageItemThumbnail? thumb = await file.GetThumbnailAsync(
                    ThumbnailMode.PicturesView,
                    240,
                    ThumbnailOptions.ResizeThumbnail);

                if (thumb != null)
                {
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(thumb);
                    item.Thumbnail = bitmap;

                    Log.trc($"{++cnt}:'{item.FilePath}'");
                }
            }
            catch
            {
                // 破損ファイルやアクセス不可ファイルはスキップ
                Log.trc("err");
            }
        }
        
        private async void ThumbnailGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not ImageItem item) return;

            var fullBitmap = new BitmapImage();
            await fullBitmap.SetSourceAsync(await (await StorageFile.GetFileFromPathAsync(item.FilePath)).OpenReadAsync());
            FullScreenImage.Source = fullBitmap;

            TopBar.Visibility = Visibility.Collapsed;
            FullScreenOverlay.Visibility = Visibility.Visible;

            if (AppWindow.Presenter is OverlappedPresenter)
            {
                AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
            }
        }

        private void CloseFullScreenButton_Click(object sender, RoutedEventArgs e)
        {
            ExitFullScreenMode();
        }

        private void OnEscapeInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            ExitFullScreenMode();

            // 他の親要素などへイベントが伝播するのを防ぎたい場合
            args.Handled = true;
        }

        private void ExitFullScreenMode()
        {
            FullScreenOverlay.Visibility = Visibility.Collapsed;
            FullScreenImage.Source = null;
            TopBar.Visibility = Visibility.Visible;

            if (AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen)
            {
                AppWindow.SetPresenter(AppWindowPresenterKind.Default);
            }
        }
        private async Task DeleteSelectedImagesAsync()
        {
            // 削除対象を先にリスト化（コレクション変更中の列挙エラーを防ぐため ToList()）
            var targets = Images.Where(item => item.IsSelected).ToList();
            if (targets.Count == 0)
            {
                return;
            }

            var cnt = 0;

            foreach (var item in targets)
            {
                if (string.IsNullOrWhiteSpace(item.FilePath))
                {
                    continue;
                }

                // 1. UI側の画像参照を解放してファイルロックを解除しやすくする
                item.Thumbnail = null;

                // 2. ファイルを削除（存在しない場合はスキップ）
                if (File.Exists(item.FilePath))
                {
                    await Task.Run(() => FileUtil.DeleteFile(item.FilePath));
                    Log.trc($"{++cnt}:'{item.FilePath}'");
                }

                // 3. ObservableCollection から削除（UIスレッド上で実行）
                Images.Remove(item);
            }

            Log.trc($"{cnt}ファイルをゴミ箱に移動しました");
        }

         private async void ThumbnailGridView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ThumbnailGridView.SelectedItem is ImageItem selectedItem && File.Exists(selectedItem.FilePath))
            {
                // ファイルロックを防ぐため、StreamからBitmapImageを生成してセットする
                using FileStream fileStream = File.OpenRead(selectedItem.FilePath);
                using IRandomAccessStream randomAccessStream = fileStream.AsRandomAccessStream();

                BitmapImage bitmapImage = new BitmapImage()
                {
                    DecodePixelWidth = 350; // ここで幅100pxに縮小デコード（メモリ節約）
                };
                await bitmapImage.SetSourceAsync(randomAccessStream);
                PreviewImage.Source = bitmapImage;
            }
            else
            {
                PreviewImage.Source = null;
            }
        }
    }
}