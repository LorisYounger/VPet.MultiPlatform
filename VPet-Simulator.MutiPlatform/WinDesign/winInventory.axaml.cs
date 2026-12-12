using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using LinePutScript;
using LinePutScript.Localization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VPet_Simulator.Core.MutiPlatform.Display.Shell;
using VPet_Simulator.Windows.Interface;

namespace VPet_Simulator.MutiPlatform
{
    /// <summary>
    /// 桌宠背包
    /// </summary>
    public partial class winInventory : VPetWindow
    {
        private readonly IMainWindow mw;
        private TextBox? _searchTextBox;
        private Run? rTotalValue;
        private Item? _detailItem;
        private int _detailCount = 1;
        private int pageSize = 1;
        private bool updatingPagination;
        private bool updatingCategory;
        private readonly Dictionary<string, List<string>> subCategories = new();
        private string? fixedCategory;
        private Predicate<Item>? selectionFilter;
        private readonly bool? selectionMode;
        private bool allowSaveSettings;
        private bool _watchBetterBuy;
        private Grid? _singleSelectedCell;
        public Dictionary<Item, int> SelectedItems { get; } = new();

        /// <summary>
        /// 构造函数，初始化物品栏窗口
        /// </summary>
        /// <param name="mw">主窗口实例</param>
        public winInventory(MainWindow mw) : this(mw, null) { }

        /// <summary>
        /// 显示物品栏窗口
        /// </summary>
        public new void Show()
        {
            if (IsLoaded) UpdateList();
            base.Show();
        }

        /// <summary>限定分类浏览，或在指定单选、多选模式下返回库存条目。</summary>
        public winInventory(IMainWindow mw, string? category, bool? multiple = null, Predicate<Item>? filter = null)
        {
            this.mw = mw;
            fixedCategory = category;
            selectionFilter = filter;
            selectionMode = multiple;
            InitializeComponent();
            Loaded += winInventory_Loaded;

            // 恢复记住的窗口大小
            var invSet = mw.Set["inventory"];
            double savedWidth = invSet.GetDouble("width");
            double savedHeight = invSet.GetDouble("height");
            if (savedWidth > 0) Width = savedWidth;
            if (savedHeight > 0) Height = savedHeight;

            var mainTypes = new List<string>();
            for (int i = 0; i < Item.ItemTypes.Count; i++)
            {
                string type = Item.ItemTypes[i];
                if (string.IsNullOrEmpty(type) || type == "Item")
                    continue;
                string mainType = Item.GetMainType(type);
                if (!subCategories.TryGetValue(mainType, out var subs))
                {
                    subs = new List<string>();
                    subCategories[mainType] = subs;
                    mainTypes.Add(mainType);
                }
                if (mainType != type && !subs.Contains(type))
                    subs.Add(type);
            }

            if (category == null)
            {
                for (int i = 0; i < mainTypes.Count; i++)
                    LsbCategory.Items.Add(new ListBoxItem { Content = ("Item_" + mainTypes[i]).Translate(), Tag = mainTypes[i] });

                string savedCategory = invSet.GetString("lastcategory") ?? "";
                if (!string.IsNullOrEmpty(savedCategory))
                {
                    string savedMain = Item.GetMainType(savedCategory);
                    int idx = mainTypes.IndexOf(savedMain);
                    if (idx >= 0)
                    {
                        LsbCategory.SelectedIndex = idx + 1;
                        RefreshSubCategories(savedMain, savedMain == savedCategory ? null : savedCategory);
                    }
                }
            }
            else
            {
                LsbCategory.IsVisible = false;
                CategoryLabel.Text = ("Item_" + category).Translate();
                if (category.IndexOf('_') < 0)
                    RefreshSubCategories(category);
            }

            // 恢复记住的排序方式
            int savedOrder = invSet.GetInt("lastorder", 0);
            if (savedOrder >= 0 && savedOrder < LsbSortRule.Items.Count)
                LsbSortRule.SelectedIndex = savedOrder;
            LsbSortAsc.SelectedIndex = invSet.GetBool("lastdesc") ? 1 : 0;
            allowSaveSettings = true;

            if (multiple == null) return;
            Title = "选择物品".Translate();
            IcCommodity.ItemTemplate = new FuncDataTemplate<Item>((_, _) =>
            {
                var cc = new ContentControl
                {
                    ContentTemplate = (IDataTemplate)Resources["InventorySelectCellTemplate"]!,
                };
                cc.Bind(ContentControl.ContentProperty, new Avalonia.Data.Binding());
                return cc;
            });
            SelectionBar.IsVisible = true;
            SelectionCountPanel.IsVisible = multiple.Value;
            ConfirmSelection.IsVisible = multiple.Value;
            if (category == null || Item.GetMainType(category) == "Food")
                BtnBetterBuy.IsVisible = true;
        }

        private void BtnBetterBuy_Click(object? sender, RoutedEventArgs e)
        {
            if (!_watchBetterBuy)
            {
                _watchBetterBuy = true;
                Activated += (_, _) => { if (IsLoaded) UpdateList(); };
            }
            var foodType = GetSelectedCategory() switch
            {
                "Food_Meal" => Food.FoodType.Meal,
                "Food_Snack" => Food.FoodType.Snack,
                "Food_Drink" => Food.FoodType.Drink,
                "Food_Functional" => Food.FoodType.Functional,
                "Food_Drug" => Food.FoodType.Drug,
                "Food_Gift" => Food.FoodType.Gift,
                _ => Food.FoodType.Food,
            };
            mw.ShowBetterBuy(foodType);
        }

        private void SelectionCellRoot_DataContextChanged(object? sender, EventArgs e)
        {
            if (sender is Grid root)
                SyncSelectionCell(root);
        }

        private void SelectionCellRoot_Loaded(object? sender, RoutedEventArgs e)
        {
            if (sender is Grid root)
                SyncSelectionCell(root);
        }

        private void SyncSelectionCell(Grid root)
        {
            if (root.FindControl<ToggleButton>("SelectToggle") is not ToggleButton toggle)
                return;
            bool isSelected = root.DataContext is Item item && SelectedItems.TryGetValue(item, out int qty);
            toggle.IsChecked = isSelected;

            if (root.FindControl<Border>("SelectQtyBar") is Border qtyBar && root.FindControl<TextBox>("TbSelectQty") is TextBox tbQty)
            {
                if (isSelected && root.DataContext is Item selectedItem && !selectedItem.IsSingle && selectedItem.Count > 1)
                {
                    int count = SelectedItems[selectedItem];
                    qtyBar.IsVisible = true;
                    tbQty.Text = count.ToString();
                    ToolTip.SetTip(tbQty, $"{count} / {selectedItem.Count}");
                }
                else
                {
                    qtyBar.IsVisible = false;
                }
            }
        }

        private void UpdateSelectionBar()
        {
            SelectionCount.Text = SelectedItems.Values.Sum().ToString();
            if (selectionMode == false)
            {
                bool visible = SelectedItems.Count > 0;
                SelectionCountPanel.IsVisible = visible;
                ConfirmSelection.IsVisible = visible;
            }
        }

        private void ApplySelectionQuantity(Grid root, int qty)
        {
            if (root.DataContext is not Item item || !SelectedItems.ContainsKey(item))
                return;
            int clamped = Math.Clamp(qty, 1, item.Count);
            SelectedItems[item] = clamped;
            if (root.FindControl<TextBox>("TbSelectQty") is TextBox tbQty)
            {
                tbQty.Text = clamped.ToString();
                ToolTip.SetTip(tbQty, $"{clamped} / {item.Count}");
            }
            UpdateSelectionBar();
        }

        private void CommitSelectionQtyTextBox(TextBox tb)
        {
            if (GetSelectCellRoot(tb) is not { } root
                || root.DataContext is not Item item
                || !SelectedItems.TryGetValue(item, out int current))
                return;
            ApplySelectionQuantity(root, int.TryParse(tb.Text?.Trim(), out int v) ? v : current);
        }

        private void SelectionCellClicked(object? sender, RoutedEventArgs e)
        {
            var cell = (ToggleButton)sender!;
            var root = (Grid)cell.Parent!;
            var item = (Item)cell.DataContext!;

            if (selectionMode == false)
            {
                var prevCell = _singleSelectedCell;
                SelectedItems.Clear();
                if (cell.IsChecked == true)
                {
                    SelectedItems[item] = 1;
                    if (item.IsSingle || item.Count <= 1)
                    {
                        DialogResult = true;
                        return;
                    }
                    _singleSelectedCell = root;
                }
                else
                {
                    _singleSelectedCell = null;
                }
                if (prevCell != null && prevCell != root)
                    SyncSelectionCell(prevCell);
                SyncSelectionCell(root);
                UpdateSelectionBar();
                return;
            }

            if (cell.IsChecked == true)
                SelectedItems[item] = SelectedItems.TryGetValue(item, out int existing)
                    ? Math.Clamp(existing, 1, item.Count)
                    : 1;
            else
                SelectedItems.Remove(item);

            SyncSelectionCell(root);
            UpdateSelectionBar();
        }

        private void SelectionQtyDecrease_Click(object? sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (GetSelectCellRoot((Control)sender!) is { DataContext: Item item } root
                && SelectedItems.TryGetValue(item, out int current))
                ApplySelectionQuantity(root, current - 1);
        }

        private void SelectionQtyIncrease_Click(object? sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (GetSelectCellRoot((Control)sender!) is { DataContext: Item item } root
                && SelectedItems.TryGetValue(item, out int current))
                ApplySelectionQuantity(root, current + 1);
        }

        private void SelectionQty_PreviewKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox tb)
            {
                CommitSelectionQtyTextBox(tb);
                e.Handled = true;
            }
        }

        private void SelectionQty_LostFocus(object? sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
                CommitSelectionQtyTextBox(tb);
        }

        private void ConfirmSelectionClicked(object? sender, RoutedEventArgs e)
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { Name: "TbSelectQty" } focusedTb)
                CommitSelectionQtyTextBox(focusedTb);
            DialogResult = true;
        }

        private void CancelSelectionClicked(object? sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private static Grid? GetSelectCellRoot(Control element)
        {
            for (StyledElement? cur = element.Parent; cur != null; cur = cur.Parent)
                if (cur is Grid { Name: "SelectCellRoot" } grid)
                    return grid;
            return null;
        }

        private void winInventory_Loaded(object? sender, RoutedEventArgs e)
        {
            UpdateList();
        }

        /// <summary>
        /// 更新物品列表
        /// </summary>
        /// <remarks>
        /// 根据搜索条件、分类、排序规则更新显示的物品列表，并计算总价值
        /// </remarks>
        public void UpdateList(bool resetPage = false)
        {
            if (mw == null) return;

            // 全部物品（用于顶部"总价值"统计）
            IEnumerable<Item> items = mw.Items.Where(x => x.Visibility);

            // 搜索
            if (_searchTextBox != null && !string.IsNullOrWhiteSpace(_searchTextBox.Text))
            {
                items = items.Where(x => x.TranslateName.Contains(_searchTextBox.Text));
            }

            //收藏
            if (_puswitch?.IsChecked == true)
            {
                items = items.Where(x => x.Star == true);
            }

            // 分类
            if (selectionFilter != null) items = items.Where(item => selectionFilter(item));
            string? activeCategory = GetSelectedCategory();
            if (activeCategory != null)
                items = items.Where(item => item.IsType(activeCategory));

            // 排序
            bool asc = LsbSortAsc.SelectedIndex == 0;
            switch (LsbSortRule.SelectedIndex)
            {
                default:
                    break;
                case 1: // 按名称
                    items = asc ? items.OrderBy(x => x.Name) : items.OrderByDescending(x => x.Name);
                    break;
                case 2: // 按数量
                    items = asc ? items.OrderBy(x => x.Count) : items.OrderByDescending(x => x.Count);
                    break;
                case 3: // 按价格
                    items = asc ? items.OrderBy(x => x.Price) : items.OrderByDescending(x => x.Price);
                    break;
            }

            var filtered = items.ToList();
            updatingPagination = true;
            pagination.MaxPage = Math.Max(1, (filtered.Count + pageSize - 1) / pageSize);
            pagination.CurrentPage = resetPage ? 1 : Math.Max(1, Math.Min(pagination.CurrentPage, pagination.MaxPage));
            updatingPagination = false;
            IcCommodity.ItemsSource = filtered.Skip((pagination.CurrentPage - 1) * pageSize).Take(pageSize).ToList();
            ItemsViewport.ScrollToHome();

            // 计算总价值（始终统计全部物品，不受分类影响）
            double totalValue = mw.Items.Sum(x => x.Price * x.Count);
            if (rTotalValue != null)
                rTotalValue.Text = totalValue.ToString("f2");

            TbNone.IsVisible = filtered.Count == 0;
        }

        /// <summary>
        /// 使用物品
        /// </summary>
        private void UseItem(Item item, int count = 1)
        {
            if (item == null || !item.CanUse) return;
            while (count-- > 0)
                item.Use(mw);
            // 没有通知，直接刷新
            UpdateList();
        }

        /// <summary>
        /// 搜索按钮点击事件处理
        /// </summary>
        private void BtnSearch_Click(object? sender, RoutedEventArgs e)
        {
            UpdateList(true);
        }

        private void ItemsViewport_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            int size = Math.Max(1, (int)(ItemsViewport.Bounds.Width / 120))
                * Math.Max(1, (int)(ItemsViewport.Bounds.Height / 110));
            if (size == pageSize) return;
            pageSize = size;
            if (IsLoaded) UpdateList();
        }

        private void pagination_CurrentPageChanged(object? sender, SelectedValueChangedRoutedEventArgs<int> e)
        {
            if (IsLoaded && !updatingPagination) UpdateList();
        }

        /// <summary>
        /// 标题搜索框加载完成事件处理
        /// </summary>
        private void TbTitleSearch_Loaded(object? sender, RoutedEventArgs e)
        {
            _searchTextBox = sender as TextBox;
        }

        /// <summary>
        /// 总价值文本加载完成事件处理
        /// </summary>
        //跨平台: Run 没有 Loaded 事件, 挂在外层 TextBlock 上, 从它的 Inlines 里按名字找
        private void rTotalValue_Loaded(object? sender, RoutedEventArgs e)
        {
            rTotalValue = (sender as TextBlock)?.Inlines?.OfType<Run>().FirstOrDefault(x => x.Name == "rTotalValue");
            var totalValue = mw.Items.Sum(x => x.Price * x.Count);
            if (rTotalValue != null)
                rTotalValue.Text = totalValue.ToString("f2");
        }


        private void RefreshSubCategories(string? mainType, string? selectSubType = null)
        {
            updatingCategory = true;
            LsbSubCategory.Items.Clear();
            if (mainType != null && subCategories.TryGetValue(mainType, out var subs) && subs.Count > 0)
            {
                LsbSubCategory.Items.Add(new ListBoxItem { Content = "全部".Translate() });
                int selectedIndex = 0;
                for (int i = 0; i < subs.Count; i++)
                {
                    string sub = subs[i];
                    LsbSubCategory.Items.Add(new ListBoxItem { Content = ("Item_" + sub).Translate(), Tag = sub });
                    if (sub == selectSubType)
                        selectedIndex = i + 1;
                }
                LsbSubCategory.SelectedIndex = selectedIndex;
                SubCategoryBar.IsVisible = true;
            }
            else
            {
                SubCategoryBar.IsVisible = false;
            }
            updatingCategory = false;
        }

        private string? GetSelectedCategory()
        {
            if (SubCategoryBar.IsVisible
                && LsbSubCategory.SelectedItem is ListBoxItem { Tag: string sub })
                return sub;
            if (fixedCategory != null)
                return fixedCategory;
            return (LsbCategory.SelectedItem as ListBoxItem)?.Tag as string;
        }

        private void LsbCategory_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (!allowSaveSettings || updatingCategory)
                return;
            RefreshSubCategories((LsbCategory.SelectedItem as ListBoxItem)?.Tag as string);
            LsbSortRule_SelectionChanged(sender, e);
        }

        /// <summary>
        /// 排序规则选择改变事件处理
        /// </summary>
        private void LsbSortRule_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (!allowSaveSettings || updatingCategory)
                return;
            var invSet = mw.Set["inventory"];
            if (fixedCategory == null)
                invSet.SetString("lastcategory", GetSelectedCategory() ?? "");
            invSet.SetInt("lastorder", LsbSortRule.SelectedIndex);
            invSet.SetBool("lastdesc", LsbSortAsc.SelectedIndex == 1);
            if (IsLoaded)
                UpdateList(true);
        }

        private void WindowX_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            if (!IsLoaded || WindowState != WindowState.Normal)
                return;
            var invSet = mw.Set["inventory"];
            invSet.SetDouble("width", Bounds.Width);
            invSet.SetDouble("height", Bounds.Height);
        }

        private void AutoSwitchesBox_Loaded(object? sender, RoutedEventArgs e)
        {
            if (selectionMode != null && sender is Control fe)
                fe.IsVisible = false;
        }

        private void Switch_AutoEatInventory_Loaded(object? sender, RoutedEventArgs e)
            => ((Switch)sender!).IsChecked = mw.Set.AutoEatInventory;

        private void Switch_AutoEatInventory_Click(object? sender, RoutedEventArgs e)
            => mw.Set.AutoEatInventory = ((Switch)sender!).IsChecked == true;

        private void Switch_AutoGiftInventory_Loaded(object? sender, RoutedEventArgs e)
            => ((Switch)sender!).IsChecked = mw.Set.AutoGiftInventory;

        private void Switch_AutoGiftInventory_Click(object? sender, RoutedEventArgs e)
            => mw.Set.AutoGiftInventory = ((Switch)sender!).IsChecked == true;

        ///// <summary>
        ///// 窗口关闭事件处理
        ///// </summary>
        //private void WindowX_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        //{
        //    IcCommodity.ItemsSource = null;
        //    HideDetail();
        //    Hide();
        //    e.Cancel = true;
        //}

        private void BtnHoverUse_Click(object? sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var btn = sender as Button;
            var item = btn?.DataContext as Item;
            if (item == null)
                return;
            UseItem(item);
        }
        private void BtnHoverView_Click(object? sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var btn = sender as Button;
            var item = btn?.DataContext as Item;
            if (item == null)
                return;
            DisplayDetail(item);
        }

        /// <summary>
        /// 物品格子单击事件处理
        /// </summary>
        //跨平台: MouseLeftButtonUp 换成 PointerReleased, 只认左键
        private void CellRoot_MouseLeftButtonUp(object? sender, PointerReleasedEventArgs e)
        {
            if (e.InitialPressMouseButton != MouseButton.Left)
                return;
            var bdr = sender as Border;
            var item = bdr?.DataContext as Item;
            if (item == null)
                return;
            DisplayDetail(item);
        }

        /// <summary>
        /// 显示物品详情界面
        /// </summary>
        /// <param name="item">要显示的物品</param>
        private void DisplayDetail(Item item)
        {
            _detailItem = item;
            _detailCount = 1;

            TextItemName.Text = item.TranslateName;
            ImageItemDetail.Source = item.ImageSource;
            TextItemPrice.Text = $"$ {item.Price:f2}";
            if (item is Food food)
                food.LoadEatTimeSource(mw);
            TextItemDesc.Text = item.Description ?? "";

            runMax.Text = item.Count.ToString();

            TbDetailCount.Text = _detailCount.ToString();
            TbtnStar.IsChecked = item.Star;
            IsMaskVisible = true;
            IsOverlayerVisible = true;
            BtnDetailUse.IsVisible = item.CanUse;
            BtnDetailSell.IsVisible = !item.IsSingle && item.Price >= 0;

            if (item.IsSingle)
            {
                spUseEnter.IsVisible = false;
                BorderIsSingle.IsVisible = true;
            }
            else
            {
                spUseEnter.IsVisible = item.CanUse || item.Price >= 0;
                BorderIsSingle.IsVisible = false;
            }
        }

        /// <summary>
        /// 隐藏物品详情界面
        /// </summary>
        private void HideDetail()
        {
            IsMaskVisible = false;
            IsOverlayerVisible = false;
        }

        /// <summary>
        /// 详情界面外部区域点击事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        /// <remarks>
        /// 点击详情界面外部区域时关闭详情界面
        /// </remarks>
        private void BorderOutDetail_MouseLeftButtonDown(object? sender, PointerPressedEventArgs e)
        {
            HideDetail();
        }

        /// <summary>
        /// 关闭详情按钮点击事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        private void ButtonCloseDetail_Click(object? sender, RoutedEventArgs e)
        {
            HideDetail();
        }

        /// <summary>
        /// 详情界面减少数量按钮点击事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        private void RbtnDetailDecrease_Click(object? sender, RoutedEventArgs e)
        {
            if (_detailItem == null)
                return;
            _detailCount = Math.Max(1, _detailCount - 1);
            TbDetailCount.Text = _detailCount.ToString();
        }

        /// <summary>
        /// 详情界面增加数量按钮点击事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        private void RbtnDetailIncrease_Click(object? sender, RoutedEventArgs e)
        {
            if (_detailItem == null)
                return;
            _detailCount = Math.Min(Math.Max(1, _detailItem.Count), _detailCount + 1);
            TbDetailCount.Text = _detailCount.ToString();
        }

        /// <summary>
        /// 详情界面数量文本框按键事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        /// <remarks>
        /// 当按下回车键时应用输入的数量
        /// </remarks>
        //跨平台: Avalonia 没有 PreviewKeyDown, 用 KeyDown
        private void TbDetailCount_PreviewKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyDetailCountFromText();
                e.Handled = true;
            }
        }

        /// <summary>
        /// 详情界面数量文本框失去焦点事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        private void TbDetailCount_LostFocus(object? sender, RoutedEventArgs e)
        {
            ApplyDetailCountFromText();
        }

        /// <summary>
        /// 从文本框应用数量设置
        /// </summary>
        /// <remarks>
        /// 验证并限制输入的数量值在有效范围内（1到物品拥有数量）
        /// </remarks>
        private void ApplyDetailCountFromText()
        {
            if (_detailItem == null)
                return;
            if (!int.TryParse(TbDetailCount.Text?.Trim(), out var v))
                v = _detailCount;
            v = Math.Max(1, v);
            v = Math.Min(Math.Max(1, _detailItem.Count), v);
            _detailCount = v;
            TbDetailCount.Text = _detailCount.ToString();
        }

        /// <summary>
        /// 详情界面使用按钮点击事件处理
        /// </summary>
        /// <param name="sender">事件发送者</param>
        /// <param name="e">事件参数</param>
        private void BtnDetailUse_Click(object? sender, RoutedEventArgs e)
        {
            if (_detailItem == null)
                return;
            ApplyDetailCountFromText();
            UseItem(_detailItem, _detailCount);
            HideDetail();
        }

        private void BtnDetailSell_Click(object? sender, RoutedEventArgs e)
        {
            var item = _detailItem;
            if (item is { IsSingle: false, Price: >= 0, Count: > 0 } && mw.Items.Contains(item))
            {
                ApplyDetailCountFromText();
                int sellCount = _detailCount;
                double proceeds = item.Price * sellCount * .5;
                item.Consume(mw, sellCount);
                mw.GameSavesData.GameSave.Money += proceeds;
                Toast("出售 {0} x{1} 成功，获得 $ {2:f2}".Translate(item.TranslateName, sellCount, proceeds),
                    2500, MessageBoxIcon.Success);
            }
            HideDetail();
            UpdateList();
        }

        private CheckBox? _puswitch;
        private void Switch_Loaded(object? sender, RoutedEventArgs e)
        {
            _puswitch = sender as CheckBox;
        }

        private void CheckBox_Checked(object? sender, RoutedEventArgs e)
        {
            if (IsLoaded)
                UpdateList(true);
        }

        private void TbtnStar_Checked(object? sender, RoutedEventArgs e)
        {
            if (_detailItem != null)
                _detailItem.Star = TbtnStar.IsChecked == true;
        }
    }
}
