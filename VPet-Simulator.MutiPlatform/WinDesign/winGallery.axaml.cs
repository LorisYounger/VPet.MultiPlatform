using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LinePutScript.Localization;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VPet_Simulator.Core.MutiPlatform.Display.Shell;
using VPet_Simulator.MutiPlatform.WinDesign.Gallery;
using VPet_Simulator.Windows.Interface;

namespace VPet_Simulator.MutiPlatform;
/// <summary>
/// 桌宠相册
/// </summary>
/// <remarks>图库通过 StorageProvider 选择文件或目录，GIF 由 ImageBehavior 播放。</remarks>
public partial class winGallery : VPetWindow
{
    private TextBox? _searchTextBox;
    private string? pendingSearch;
    MainWindow mw;
    private List<Photo>? filteredPhotos;
    private readonly Dictionary<(string Zip, string Path, bool Gray), Bitmap> thumbnails = new();
    private readonly Queue<(string Zip, string Path, bool Gray)> thumbnailOrder = new();
    private const int MaxThumbCacheEntries = 240;
    private CancellationTokenSource? pageLoad;
    private int detailVersion;
    private AnimatedBitmap? detailImage;

    public winGallery(MainWindow mw)
    {
        InitializeComponent();
        this.mw = mw;

        //每次打开的时候都检查下是否解锁, 并自动解锁
        //这个解锁条件可以塞到 保存前的检查里面
        mw.CheckGalleryUnlock();

        //tag分类
        var tags = mw.Photos.SelectMany(p => p.TagsTrans).GroupBy(item => item) // 按照每个元素进行分组
            .Select(group => new { Item = group.Key, Count = group.Count() }) // 选择元素及其出现次数
            .OrderByDescending(x => x.Count) // 按出现次数降序排序
            .Select(x => x.Item); // 选择去重后的元素
        ToggleButtonGroupTags.ItemsSource = tags;
        Loaded += (_, _) =>
        {
            if (filteredPhotos == null)
                RefreshList();
        };
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        pageLoad?.Cancel();
        pageLoad?.Dispose();
        HideDetail();
        AutoUniformGridImages.Children.Clear();
        foreach (var bitmap in thumbnails.Values)
            bitmap.Dispose();
        thumbnails.Clear();
        thumbnailOrder.Clear();
        mw.winGallery = null;
    }

    private void Button_Loaded(object? sender, RoutedEventArgs e)
    {
        ((Button)sender!).Content = "照片图库".Translate() + mw.PrefixSave;
    }

    private void BtnSearch_Click(object? sender, RoutedEventArgs e)
    {
        RefreshList();
    }

    private void TbTitleSearch_Loaded(object? sender, RoutedEventArgs e)
    {
        _searchTextBox = (TextBox)sender!;
        if (pendingSearch != null)
        {
            Search(pendingSearch);
            pendingSearch = null;
        }
        else if (filteredPhotos == null) RefreshList();
    }

    /// <summary>打开指定图片的搜索结果；多个名称用 | 分隔，清除会遮蔽新奖励的旧筛选。</summary>
    public void Search(string search)
    {
        // 首次 Show 时标题模板可能尚未加载，搜索在输入框 Loaded 后应用。
        if (_searchTextBox == null)
        {
            pendingSearch = search;
            return;
        }
        process = true;
        _searchTextBox.Text = search;
        ToggleButtonIllustration.IsChecked = ToggleButtonThumbnail.IsChecked = true;
        ToggleButtonLocked.IsChecked = false;
        ToggleButtonUnlocked.IsChecked = true;
        CheckBoxFavorite.IsChecked = false;
        ToggleButtonGroupTags.SelectedItems!.Clear();
        OrderBox.SelectedIndex = 2;
        pagination.CurrentPage = 1;
        HideDetail();
        process = false;
        RefreshList();
    }

    private void ToggleButtonGroupTags_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RefreshList();
    }

    private void ToggleButtonSearchParameters_CheckChanged(object? sender, RoutedEventArgs e)
    {
        RefreshList();

    }
    bool process = false;
    public void RefreshList() => RefreshList(true);

    private void RefreshList(bool rebuildFilter)
    {
        if (!IsLoaded || IsClosed || process)
            return;
        process = true;
        try
        {
            if (rebuildFilter || filteredPhotos == null)
                filteredPhotos = FilterPhotos();

            pageLoad?.Cancel();
            pageLoad?.Dispose();
            pageLoad = new CancellationTokenSource();
            AutoUniformGridImages.Children.Clear();

            int pageSize = Math.Max(1, AutoUniformGridImages.Rows) * Math.Max(1, AutoUniformGridImages.Columns);
            pagination.MaxPage = Math.Max(1, (filteredPhotos.Count + pageSize - 1) / pageSize);
            pagination.CurrentPage = Math.Clamp(pagination.CurrentPage, 1, pagination.MaxPage);
            int start = (pagination.CurrentPage - 1) * pageSize;
            int end = Math.Min(start + pageSize, filteredPhotos.Count);
            BorderEmpty.IsVisible = start == end;

            // 在挂载新控件前腾出本页空间，避免淘汰仍在显示的位图。
            while (thumbnailOrder.Count + (end - start) > MaxThumbCacheEntries && thumbnailOrder.TryDequeue(out var oldest))
            {
                thumbnails.Remove(oldest, out var evicted);
                evicted!.Dispose();
            }

            var pending = new List<(Photo Photo, bool Gray, Image Target)>();
            for (int i = start; i < end; i++)
            {
                var photo = filteredPhotos[i];
                Image target;
                if (photo.IsUnlock)
                {
                    var item = new UnLockedGalleryItemUc(photo, mw);
                    AutoUniformGridImages.Children.Add(item);
                    target = item.Thumbnail;
                }
                else
                {
                    var item = new LockedGalleryItemUc(photo, mw);
                    AutoUniformGridImages.Children.Add(item);
                    target = item.Thumbnail;
                }
                if (thumbnails.TryGetValue((photo.Zip, photo.Path, !photo.IsUnlock), out var cached))
                    target.Source = cached;
                else
                    pending.Add((photo, !photo.IsUnlock, target));
            }
            if (pending.Count > 0)
                _ = LoadThumbnailsAsync(pending, pageLoad.Token);
        }
        finally
        {
            process = false;
        }
    }

    private List<Photo> FilterPhotos()
    {
        var terms = (_searchTextBox?.Text ?? "").Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var tags = ToggleButtonGroupTags.SelectedItems!.Cast<string>().ToArray();
        bool favorite = CheckBoxFavorite.IsChecked == true;
        bool illustration = ToggleButtonIllustration.IsChecked == true;
        bool thumbnail = ToggleButtonThumbnail.IsChecked == true;
        bool locked = ToggleButtonLocked.IsChecked == true;
        bool unlocked = ToggleButtonUnlocked.IsChecked == true;

        var photos = new List<Photo>();
        var unlockedPhotos = new List<Photo>();
        foreach (var photo in mw.Photos)
        {
            if (locked != unlocked && photo.IsUnlock != unlocked) continue;
            if (favorite && !photo.IsStar) continue;
            if (illustration != thumbnail && (illustration ? photo.Type == Photo.PhotoType.Thumbnail : photo.Type == Photo.PhotoType.Illustration))
                continue;
            if (tags.Length > 0 && !tags.All(photo.TagsTrans.Contains)) continue;
            if (terms.Length > 0)
            {
                string? description = null;
                if (!terms.Any(term => photo.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || photo.Description.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || photo.TranslateName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (description ??= photo.Description.Translate()).Contains(term, StringComparison.OrdinalIgnoreCase)))
                    continue;
            }
            (photo.IsUnlock ? unlockedPhotos : photos).Add(photo);
        }
        photos.AddRange(unlockedPhotos);
        return OrderBox.SelectedIndex switch
        {
            1 => photos.OrderBy(p => p.TranslateName).ToList(),
            2 => photos.OrderByDescending(p => p.PlayerInfo?.UnlockTime ?? DateTime.MinValue).ToList(),
            _ => photos
        };
    }

    internal void ShowUnlocked(LockedGalleryItemUc locked, Photo photo)
    {
        var item = new UnLockedGalleryItemUc(photo, mw);
        var children = AutoUniformGridImages.Children;
        children[children.IndexOf(locked)] = item;
        if (thumbnails.TryGetValue((photo.Zip, photo.Path, false), out var cached))
            item.Thumbnail.Source = cached;
        else
            _ = LoadThumbnailsAsync([(photo, false, item.Thumbnail)], pageLoad!.Token);
    }

    private async Task LoadThumbnailsAsync(List<(Photo Photo, bool Gray, Image Target)> pending, CancellationToken token)
    {
        var groups = pending.GroupBy(item => item.Photo.ResolveZipPath(mw)).ToList();
        // Parallel.ForEachAsync 串行取下一项，最多同时保留四份待解码的图片数据。
        IEnumerable<(Photo Photo, bool Gray, Image Target, MemoryStream? Data)> ReadEntries()
        {
            foreach (var group in groups)
            {
                token.ThrowIfCancellationRequested();
                ZipArchive? archive = null;
                try
                {
                    if (group.Key != null)
                        archive = ZipFile.OpenRead(group.Key);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }

                using (archive)
                {
                    foreach (var item in group)
                    {
                        token.ThrowIfCancellationRequested();
                        MemoryStream? data = null;
                        try
                        {
                            var entry = archive?.GetEntry(item.Photo.Path);
                            if (entry != null)
                            {
                                using var input = entry.Open();
                                data = new MemoryStream();
                                input.CopyTo(data);
                                data.Position = 0;
                            }
                        }
                        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
                        {
                            data?.Dispose();
                            data = null;
                        }
                        yield return (item.Photo, item.Gray, item.Target, data);
                    }
                }
            }
        }

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 4),
            CancellationToken = token
        };
        try
        {
            await Parallel.ForEachAsync(ReadEntries(), options, async (item, ct) =>
            {
                Bitmap? bitmap = null;
                using (item.Data)
                {
                    if (ct.IsCancellationRequested) return;
                    if (item.Data != null)
                    {
                        try { bitmap = Photo.DecodeThumbnail(item.Data, 360, 280, item.Gray); }
                        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or NotSupportedException) { }
                    }
                }
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested)
                    {
                        bitmap?.Dispose();
                        return;
                    }
                    if (bitmap == null)
                    {
                        item.Target.Source = ImageResources.NewSafeBitmapImage(ImageResources.ErrorImage);
                        return;
                    }
                    var key = (item.Photo.Zip, item.Photo.Path, item.Gray);
                    if (thumbnails.TryAdd(key, bitmap))
                        thumbnailOrder.Enqueue(key);
                    else
                        bitmap.Dispose();
                    item.Target.Source = thumbnails[key];
                }, DispatcherPriority.Background);
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private Photo? nowphoto;
    public async void DisplayDetail(Photo photo)
    {
        int version = ++detailVersion;
        ClearDetailImage();
        nowphoto = photo;
        LablePhotoLoading.IsVisible = true;
        TextBlockPhotoDetailTitle.Text = photo.TranslateName;
        TextBlockPhotoDetailDescription.Text = "解锁时间".Translate() + ": " + photo.PlayerInfo!.UnlockTime.ToString() + '\n' + photo.Description.Translate();
        IsMaskVisible = true;
        IsOverlayerVisible = true;
        if (photo.Type == Photo.PhotoType.Illustration)
        {
            DisplayGrid.Margin = new Thickness(50, 40, 50, 40);
        }
        else
        {
            DisplayGrid.Margin = new Thickness(150, 120, 150, 120);
        }
        AnimatedBitmap img;
        try
        {
            img = await Task.Run(() => photo.GetGifImage(mw));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            img = AnimatedBitmap.FromBitmap(ImageResources.NewSafeBitmapImage(ImageResources.ErrorImage));
        }
        if (version != detailVersion)
        {
            img.Dispose();
            return;
        }
        detailImage = img;
        ImageBehavior.SetAnimatedSource(ImagePhotoDetail, img);
        LablePhotoLoading.IsVisible = false;
    }

    private void HideDetail()
    {
        detailVersion++;
        ClearDetailImage();
        IsMaskVisible = IsOverlayerVisible = false;
    }

    private void ClearDetailImage()
    {
        ImageBehavior.SetAnimatedSource(ImagePhotoDetail, null);
        detailImage?.Dispose();
        detailImage = null;
    }

    private void BorderOutDetail_MouseLeftButtonDown(object? sender, PointerPressedEventArgs e) => HideDetail();

    private void ButtonClose_Click(object? sender, RoutedEventArgs e) => HideDetail();

    private void ButtonCopy_Click(object? sender, RoutedEventArgs e)
    {
        if (nowphoto == null)
            return;
        nowphoto.CopyImageToClipboard(mw);
        Toast(message: "已复制图片！".Translate(),
                     icon: MessageBoxIcon.Info);
    }

    private async void ButtonSave_Click(object? sender, RoutedEventArgs e)
    {
        if (nowphoto == null)
            return;
        string ext = nowphoto.Path.Split('.').Last();
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions()
        {
            SuggestedFileName = nowphoto.FilePath(),
            FileTypeChoices = new[] { new FilePickerFileType(ext) { Patterns = new[] { "*." + ext } } },
        });
        if (file?.TryGetLocalPath() is string path)
        {
            Task.Run(() =>
                {
                    nowphoto.SaveAs(mw, path);
                    Dispatcher.UIThread.Invoke(() =>
                     Toast(
                        message: "已保存图片！".Translate(),
                        icon: MessageBoxIcon.Info
                    ));
                });
        }
    }

    private async void ButtonExportAll_Click(object? sender, RoutedEventArgs e)
    {
        var selectedPhotos = mw.Photos.FindAll(p =>
                p.IsUnlock == true);
        if (selectedPhotos.Count == 0)
        {
            Toast(
                message: "当前没有解锁任何图片！".Translate(),
                icon: MessageBoxIcon.Error
            );
            return;
        }
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions());
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is string folderName)
        {
            Task.Run(() =>
            {
                foreach (var photo in selectedPhotos)
                {
                    photo.SaveAs(mw, photo.FilePath(folderName));
                }
                Dispatcher.UIThread.Invoke(() => Toast(
                          message: "已导出全部解锁的图片！".Translate(),
                          icon: MessageBoxIcon.Info
                      ));
            });
        }
    }

    private async void ButtonExportSele_Click(object? sender, RoutedEventArgs e)
    {
        var selectedPhotos = new List<Photo>();
        foreach (var item in AutoUniformGridImages.Children)
        {
            if (item is UnLockedGalleryItemUc unlockedItem
                && unlockedItem.IsSelected)
            {
                selectedPhotos.Add(unlockedItem.Photo);
            }
        }
        if (selectedPhotos.Count == 0)
        {
            Toast(
                message: "当前没有选中任何图片！".Translate(),
                icon: MessageBoxIcon.Error
            );
            return;
        }
        else if (selectedPhotos.Count == 1)
        {
            nowphoto = selectedPhotos[0];
            string ext = nowphoto.Path.Split('.').Last();
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions()
            {
                SuggestedFileName = nowphoto.FilePath(),
                FileTypeChoices = new[] { new FilePickerFileType(ext) { Patterns = new[] { "*." + ext } } },
            });
            if (file?.TryGetLocalPath() is string path)
            {
                Task.Run(() =>
                {
                    nowphoto.SaveAs(mw, path);
                    Dispatcher.UIThread.Invoke(() =>
                     Toast(
                        message: "已保存图片！".Translate(),
                        icon: MessageBoxIcon.Info
                    ));
                });
            }
        }
        else
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions());
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is string folderName)
            {
                foreach (var photo in selectedPhotos)
                {
                    photo.SaveAs(mw, photo.FilePath(folderName));
                }
                Toast(
                    message: "已导出选中的图片！".Translate(),
                    icon: MessageBoxIcon.Info
                );
            }
        }
    }


    private void Pagination_CurrentPageChanged(object? sender, SelectedValueChangedRoutedEventArgs<int> e) => RefreshList(false);

    private void AutoUniformGridImages_Changed(object? sender, RoutedEventArgs e) => RefreshList(false);

    private void CheckBoxALL_Checked(object? sender, RoutedEventArgs e)
    {
        bool isc = CheckBoxALL.IsChecked == true;
        foreach (var item in AutoUniformGridImages.Children)
        {
            if (item is UnLockedGalleryItemUc unlockedItem)
            {
                unlockedItem.IsSelected = isc;
            }
        }
    }

}
