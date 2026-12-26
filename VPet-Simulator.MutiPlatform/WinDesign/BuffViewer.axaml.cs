using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Automation;
using Avalonia.Styling;
using LinePutScript.Localization;
using System;
using System.Collections.Generic;
using System.Text;
using VPet_Simulator.Windows.Interface;
namespace VPet_Simulator.MutiPlatform;

/// <summary>工具栏图标入口与独立浮层；仅在打开时读取 Buff，不参与业务结算。</summary>
public partial class BuffViewer : Border, IDisposable
{
    private const int MaxVisibleEffects = 9;
    private const int IconsPerRow = 5;
    private readonly MainWindow mw;
    private readonly UniformGrid icons = new();
    private readonly Popup popup;
    private readonly DispatcherTimer hoverDelay;
    private readonly DispatcherTimer countdown;
    private bool pinned;
    private Buff.Effect? efficiency;
    private int category;
    internal Border Entry { get; } = new();

    public BuffViewer(MainWindow mw)
    {
        this.mw = mw;
        InitializeComponent();
        Entry.Child = icons;
        Entry.Padding = new Thickness(0);
        Entry.Background = Brushes.Transparent;
        Entry.HorizontalAlignment = HorizontalAlignment.Right;
        Entry.VerticalAlignment = VerticalAlignment.Center;
        Entry.IsVisible = false;
        Entry.Focusable = true;
        Grid.SetColumn(Entry, 2);
        Grid.SetColumnSpan(Entry, 3);
        var panel = mw.Main.ToolBar.gdPanel;
        panel.RowDefinitions[0].MinHeight = 30;
        panel.RowDefinitions[0].Height = GridLength.Auto;

        // Popup 不参与 Main 的 Viewbox 缩放、布局和裁剪，由 Avalonia 处理屏幕边缘放置。
        popup = new Popup
        {
            Child = this,
            PlacementTarget = Entry,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            IsLightDismissEnabled = false
        };
        mw.Main.ToolBar.gdPanel.Children.Add(popup);
        countdown = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        countdown.Tick += (_, _) => UpdateRemainingTime();
        hoverDelay = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(200) };
        hoverDelay.Tick += (_, _) =>
        {
            hoverDelay.Stop();
            if (Entry.IsPointerOver || IsPointerOver) popup.IsOpen = true;
            else if (!pinned) popup.IsOpen = false;
        };
        popup.Opened += (_, _) =>
        {
            RefreshEntry();
            if (!popup.IsOpen) return;
            mw.Main.ToolBar.CloseTimer.Stop();
            mw.Main.ToolBar.closePanelTimer.Stop();
        };
        popup.Closed += Popup_Closed;
        Entry.PointerEntered += (_, _) =>
        {
            hoverDelay.Stop();
            if (!popup.IsOpen)
            {
                hoverDelay.Interval = TimeSpan.FromMilliseconds(200);
                hoverDelay.Start();
            }
        };
        Entry.PointerExited += (_, _) =>
        {
            if (!pinned)
            {
                hoverDelay.Interval = TimeSpan.FromMilliseconds(600);
                hoverDelay.Start();
            }
        };
        Entry.PointerPressed += (_, e) => { e.Handled = true; TogglePin(); };
        Entry.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space) { e.Handled = true; TogglePin(); }
        };
        PointerEntered += (_, _) => hoverDelay.Stop();
        PointerExited += (_, _) =>
        {
            if (!pinned)
            {
                hoverDelay.Interval = TimeSpan.FromMilliseconds(600);
                hoverDelay.Start();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { popup.IsOpen = false; e.Handled = true; }
        };
        Entry.AttachedToVisualTree += Entry_Loaded;
        Entry.DetachedFromVisualTree += Entry_Unloaded;
    }

    private void Entry_Loaded(object? sender, VisualTreeAttachmentEventArgs e)
    {
        mw.Main.ToolBar.EventMenuPanelShow += RefreshEntry;
        mw.Main.ToolBar.PointerExited += PauseAutoHide;
        mw.Main.ToolBar.BdrPanel.PointerExited += PauseAutoHide;
        mw.Main.ToolBar.gdPanel.PropertyChanged += Panel_IsVisibleChanged;
        mw.AddHandler(InputElement.PointerPressedEvent, Host_PreviewMouseDown, RoutingStrategies.Tunnel);
        mw.Deactivated += Host_Deactivated;
        if (mw.Main.ToolBar.gdPanel.IsVisible) RefreshEntry();
    }

    private void Entry_Unloaded(object? sender, VisualTreeAttachmentEventArgs? e)
    {
        popup.IsOpen = false;
        hoverDelay.Stop();
        countdown.Stop();
        mw.Main.ToolBar.EventMenuPanelShow -= RefreshEntry;
        mw.Main.ToolBar.PointerExited -= PauseAutoHide;
        mw.Main.ToolBar.BdrPanel.PointerExited -= PauseAutoHide;
        mw.Main.ToolBar.gdPanel.PropertyChanged -= Panel_IsVisibleChanged;
        mw.RemoveHandler(InputElement.PointerPressedEvent, Host_PreviewMouseDown);
        mw.Deactivated -= Host_Deactivated;
    }

    private void PauseAutoHide(object sender, PointerEventArgs e)
    {
        if (!popup.IsOpen) return;
        mw.Main.ToolBar.CloseTimer.Stop();
        mw.Main.ToolBar.closePanelTimer.Stop();
    }

    private void Popup_Closed(object? sender, EventArgs e)
    {
        pinned = false;
        popup.IsLightDismissEnabled = false;
        hoverDelay.Stop();
        countdown.Stop();
        if (TopLevel.GetTopLevel(Entry) != null && mw.Main.ToolBar.IsVisible && !mw.Main.ToolBar.IsPointerOver)
        {
            mw.Main.ToolBar.CloseTimer.Start();
            mw.Main.ToolBar.closePanelTimer.Start();
        }
    }

    private void TogglePin()
    {
        hoverDelay.Stop();
        if (pinned) popup.IsOpen = false;
        else
        {
            pinned = true;
            popup.IsLightDismissEnabled = true;
            popup.IsOpen = true;
            (category == 1 ? BenefitTab : category == 2 ? DebuffTab : category == 3 ? SpecialTab : category == 4 ? OverviewTab : AllTab).Focus();
        }
    }

    private void Panel_IsVisibleChanged(object sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (!mw.Main.ToolBar.gdPanel.IsVisible) popup.IsOpen = false;
    }

    private void Host_PreviewMouseDown(object sender, PointerPressedEventArgs e)
    {
        if (!Entry.IsPointerOver && !IsPointerOver) popup.IsOpen = false;
    }

    private void Host_Deactivated(object? sender, EventArgs e) => popup.IsOpen = false;

    private void RefreshEntry()
    {
        // 定时器会删除到期效果。入口与详情使用同一次读取，创建控件时不占用列表锁。
        var effects = mw.Buff.Effects;
        List<Buff.Effect> visible;
        lock (effects)
            visible = effects.FindAll(effect => !effect.IsExpired);

        // 效率已由 FunctionSpend 结算，只在面板展示。
        if (!mw.Main.Core.Controller!.EnableFunction || mw.Main.State != VPet_Simulator.Core.MutiPlatform.Display.Main.WorkingState.Work || mw.Main.NowWork == null || mw.Main.WorkEfficiency == 1)
            efficiency = null;
        else
        {
            double percent = Math.Round((mw.Main.WorkEfficiency - 1) * 100);
            string description = (percent >= 0
                ? "{0} 当前状态很好! 工作／学习／娱乐效率提升{1}%"
                : "{0} 当前状态不佳, 工作／学习／娱乐效率降低{1}%").Translate(mw.Main.Core.Save!.Name, Math.Abs(percent));
            if (efficiency == null || efficiency.Description != description)
            {
                efficiency = new Buff.Effect
                {
                    SourceKey = "core:efficiency",
                    Name = "状态效率".Translate(),
                    Source = "当前状态".Translate(),
                    Description = description,
                    IsDebuff = percent < 0,
                    Icon = percent < 0 ? "\uEC96" : "\uEC8D",
                    Activity = PetActivity.Work | PetActivity.Study | PetActivity.Play
                };
            }
            visible.Add(efficiency);
        }

        int count = visible.Count, iconIndex = 0;
        for (; iconIndex < count && iconIndex < MaxVisibleEffects; iconIndex++)
        {
            var effect = visible[iconIndex];
            TextBlock icon;
            if (iconIndex < icons.Children.Count && ReferenceEquals(((TextBlock)icons.Children[iconIndex]).Tag, effect))
                icon = (TextBlock)icons.Children[iconIndex];
            else
            {
                icon = new TextBlock { Tag = effect, Text = effect.Icon, Width = 24, Height = 24, FontSize = 22 };
                icon.FontFamily = (FontFamily)this.FindResource("RemixIcon")!;
                if (iconIndex < icons.Children.Count) icons.Children.RemoveAt(iconIndex);
                icons.Children.Insert(iconIndex, icon);
            }
            var brush = (IBrush)this.FindResource(AccentResource(effect))!;
            if (icon.Foreground != brush) icon.Foreground = brush;
        }
        if (count > MaxVisibleEffects)
        {
            if (iconIndex == icons.Children.Count || ((TextBlock)icons.Children[iconIndex]).Tag != null)
            {
                var more = new TextBlock { Text = "\uEF79", Width = 24, Height = 24, FontSize = 22 };
                more.FontFamily = (FontFamily)this.FindResource("RemixIcon")!;
                more.Foreground = (IBrush)this.FindResource("DARKPrimary")!;
                icons.Children.Insert(iconIndex, more);
            }
            iconIndex++;
        }
        while (icons.Children.Count > iconIndex) icons.Children.RemoveAt(icons.Children.Count - 1);
        icons.Columns = Math.Min(IconsPerRow, Math.Max(1, iconIndex));
        Entry.IsVisible = count != 0;
        AutomationProperties.SetName(Entry, "增减益：{0}".Translate(count));
        if (count == 0) popup.IsOpen = false;
        else if (popup.IsOpen) Refresh(visible);
    }

    public void Dispose()
    {
        popup.Closed -= Popup_Closed;
        Entry.AttachedToVisualTree -= Entry_Loaded;
        Entry.DetachedFromVisualTree -= Entry_Unloaded;
        Entry_Unloaded(this, null);
        mw.Main.ToolBar.gdPanel.Children.Remove(popup);
    }

    private string AccentResource(Buff.Effect effect)
    {
        bool active = mw.Buff.IsActivityActive(effect.Activity);
        if (effect.IsDebuff == true) return active ? "BuffDebuff" : "BuffInactiveDebuff";
        if (effect.IsDebuff == null) return active ? "PrimaryText" : "BuffInactiveSpecial";
        return active ? "DARKPrimary" : "BuffInactiveBenefit";
    }

    // 已翻译的日程和插件文本保留原文，不记入未翻译列表。
    private static string TranslateEffectText(string text) => LocalizeCore.CurrentLPS != null
        && LocalizeCore.CurrentLPS.Assemblage.TryGetValue(text, out var line) ? line.GetString() : text;

    private void Refresh(List<Buff.Effect> effects)
    {
        int rowIndex = 0, benefits = 0, debuffs = 0, special = 0;
        bool finite = false;
        var template = (DataTemplate)Resources["BuffRow"]!;
        foreach (var effect in effects)
        {
            if (effect.IsDebuff == true) debuffs++;
            else if (effect.IsDebuff == null) special++;
            else benefits++;
            finite |= effect.EndTime != DateTime.MaxValue;

            // 用 Effect 引用复用实际条目，SourceKey 并不是唯一行标识。
            Expander? row = null;
            for (int j = rowIndex; j < Rows.Children.Count; j++)
            {
                var candidate = (Expander)Rows.Children[j];
                if (!ReferenceEquals(candidate.DataContext, effect)) continue;
                row = candidate;
                if (j != rowIndex)
                {
                    Rows.Children.RemoveAt(j);
                    Rows.Children.Insert(rowIndex, row);
                }
                break;
            }
            if (row == null)
            {
                var built = TemplateContent.Load(template.Content)!;
                row = (Expander)built.Result;
                NameScope.SetNameScope(row, built.NameScope);
                row.DataContext = effect;
                row.FindControl<TextBlock>("NameText")!.Text = string.IsNullOrWhiteSpace(effect.Name)
                    ? (string.IsNullOrWhiteSpace(effect.Source) ? "未命名效果".Translate() : TranslateEffectText(effect.Source)) : TranslateEffectText(effect.Name);
                row.FindControl<TextBlock>("SourceText")!.Text = "来源：{0}".Translate(
                    string.IsNullOrWhiteSpace(effect.Source) ? "未知来源".Translate() : TranslateEffectText(effect.Source));
                row.FindControl<TextBlock>("TypeText")!.Text = (effect.IsDebuff == true ? "减益" : effect.IsDebuff == null ? "特殊" : "增益").Translate();
                row.FindControl<TextBlock>("ActivityText")!.Text = "适用活动：{0}".Translate(ActivityName(effect.Activity));
                var description = row.FindControl<TextBlock>("DescriptionText")!;
                description.Text = string.IsNullOrWhiteSpace(effect.Description) ? "" : TranslateEffectText(effect.Description);
                description.IsVisible = !string.IsNullOrWhiteSpace(effect.Description);
                var summary = row.FindControl<TextBlock>("SummaryText")!;
                summary.Text = description.Text;
                if (string.IsNullOrWhiteSpace(effect.Description)) summary.IsVisible = false;
                else
                {
                    row.PropertyChanged += (_, e) => { if (e.Property == Expander.IsExpandedProperty) summary.IsVisible = !row.IsExpanded; };
                }

                var values = new StringBuilder();
                var activity = effect.Activity & PetActivity.All;
                bool item = activity == PetActivity.TakeItem;
                void AddValue(string name, double value, bool multiplier = true)
                {
                    if (value == (multiplier ? 1 : 0)) return;
                    if (values.Length != 0) values.AppendLine();
                    values.Append(name.Translate()).Append(' ').Append(multiplier ? "×" : value > 0 ? "+" : "")
                        .Append(value.ToString(multiplier ? "G" : "0.##%"));
                }
                AddValue("体力获取倍率", effect.Strength);
                AddValue("饱腹度获取倍率", effect.Food);
                AddValue("口渴值获取倍率", effect.Drink);
                AddValue("心情获取倍率", effect.Feeling);
                AddValue("健康获取倍率", effect.Health);
                AddValue("体力消耗倍率", effect.StrengthCost);
                AddValue("饱腹度消耗倍率", effect.FoodCost);
                AddValue("口渴值消耗倍率", effect.DrinkCost);
                AddValue("心情消耗倍率", effect.FeelingCost);
                AddValue("健康消耗倍率", effect.HealthCost);
                AddValue("金钱收益倍率", effect.Money);
                AddValue(item ? "物品经验收益倍率" : "经验获取倍率", effect.Experience);
                AddValue(item ? "物品好感度收益倍率" : "好感度获取倍率", effect.Likability);
                AddValue(activity == PetActivity.Work ? "工作金钱收益倍率" : activity == PetActivity.Study ? "学习经验收益倍率"
                    : activity == PetActivity.Play ? "娱乐经验收益倍率" : "工作／学习／娱乐收益倍率", effect.Reward);
                AddValue("体力／饱腹度／口渴值上限", effect.StrengthMax, false);
                AddValue("心情上限", effect.FeelingMax, false);
                var valueText = row.FindControl<TextBlock>("ValuesText")!;
                valueText.Text = values.Length == 0 ? effect.EmptyString : values.ToString();
                valueText.IsVisible = !string.IsNullOrWhiteSpace(valueText.Text);
                Rows.Children.Insert(rowIndex, row);
            }
            string accent = AccentResource(effect);
            var accentBrush = (IBrush)this.FindResource(accent);
            if (row.BorderBrush != accentBrush) row.BorderBrush = accentBrush;
            bool active = mw.Buff.IsActivityActive(effect.Activity);
            var background = (IBrush)this.FindResource(active
                ? effect.IsDebuff == true ? "BuffDebuffBackground" : effect.IsDebuff == null ? "BuffSpecialBackground" : "DARKPrimaryTrans4"
                : effect.IsDebuff == true ? "BuffInactiveDebuffBackground" : effect.IsDebuff == null ? "BuffSpecialBackground" : "BuffInactiveBenefitBackground");
            if (row.Background != background) row.Background = background;
            row.FindControl<TextBlock>("InactiveText")!.IsVisible = !active;
            rowIndex++;
        }
        while (Rows.Children.Count > rowIndex) Rows.Children.RemoveAt(Rows.Children.Count - 1);
        AllTab.Content = "全部({0})".Translate(rowIndex);
        BenefitTab.Content = "增益({0})".Translate(benefits);
        DebuffTab.Content = "减益({0})".Translate(debuffs);
        SpecialTab.Content = "特殊({0})".Translate(special);
        CurrentActivityText.Text = "当前：{0}".Translate(ActivityName(mw.Activity));
        FilterRows();
        UpdateRemainingTime();
        if (finite) countdown.Start();
        else countdown.Stop();
    }

    private void UpdateRemainingTime()
    {
        var now = DateTime.Now;
        foreach (Expander row in Rows.Children)
        {
            var effect = (Buff.Effect)row.DataContext;
            if (effect.IsExpired)
            {
                RefreshEntry();
                return;
            }
            if (category == 4 || !row.IsVisible) continue;
            string duration;
            if (effect.EndTime == DateTime.MaxValue) duration = "永久".Translate();
            else
            {
                var remaining = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((effect.EndTime - now).TotalSeconds)));
                duration = remaining.TotalDays >= 1 ? "{0}天{1}小时".Translate((int)remaining.TotalDays, remaining.Hours)
                    : remaining.TotalHours >= 1 ? "{0}小时{1}分".Translate((int)remaining.TotalHours, remaining.Minutes)
                    : remaining.TotalMinutes >= 1 ? "{0}分{1}秒".Translate((int)remaining.TotalMinutes, remaining.Seconds)
                    : "{0}秒".Translate(remaining.Seconds);
            }
            var text = row.FindControl<TextBlock>("DurationText")!;
            if (text.Text != duration) text.Text = duration;
        }
    }

    private void FilterRows()
    {
        bool overview = category == 4;
        Rows.IsVisible = !overview;
        OverviewRows.IsVisible = overview;
        if (overview)
        {
            int overviewIndex = 0;
            var template = (DataTemplate)Resources["OverviewRow"]!;
            void AddOverview(string label, string? value, string accent, string? badgeBackground = null)
            {
                Border item;
                if (overviewIndex < OverviewRows.Children.Count)
                    item = (Border)OverviewRows.Children[overviewIndex];
                else
                {
                    var built = TemplateContent.Load(template.Content)!;
                    item = (Border)built.Result;
                    NameScope.SetNameScope(item, built.NameScope);
                    OverviewRows.Children.Add(item);
                }
                var accentBrush = (IBrush)this.FindResource(accent)!;
                var accentBar = item.FindControl<Border>("AccentBar")!;
                if (accentBar.Background != accentBrush) accentBar.Background = accentBrush;
                var labelText = item.FindControl<TextBlock>("LabelText")!;
                if (labelText.Text != label) labelText.Text = label;
                var badge = item.FindControl<Border>("ValueBadge")!;
                if (value == null) badge.IsVisible = false;
                else
                {
                    badge.IsVisible = true;
                    var bgBrush = (IBrush)this.FindResource(badgeBackground!)!;
                    if (badge.Background != bgBrush) badge.Background = bgBrush;
                    var valueText = item.FindControl<TextBlock>("ValueText")!;
                    if (valueText.Text != value) valueText.Text = value;
                    if (valueText.Foreground != accentBrush) valueText.Foreground = accentBrush;
                }
                overviewIndex++;
            }
            void AddModifier(string name, double value, bool higherIsBetter, bool multiplier = true)
            {
                double rounded = Math.Round(value, 4);
                double baseline = multiplier ? 1 : 0;
                if (rounded == baseline) return;
                bool benefit = higherIsBetter ? rounded > baseline : rounded < baseline;
                string text = multiplier ? "×" + rounded.ToString("G")
                    : (rounded > 0 ? "+" : "") + rounded.ToString("0.##%");
                AddOverview(name.Translate(), text,
                    benefit ? "DARKPrimary" : "BuffDebuff",
                    benefit ? "DARKPrimaryTrans4" : "BuffDebuffBackground");
            }

            var modifiers = mw.Buff.GetAttributeMultipliers(mw.Activity, out var limits);
            AddModifier("体力获取倍率", modifiers.Strength, true);
            AddModifier("饱腹度获取倍率", modifiers.Food, true);
            AddModifier("口渴值获取倍率", modifiers.Drink, true);
            AddModifier("心情获取倍率", modifiers.Feeling, true);
            AddModifier("健康获取倍率", modifiers.Health, true);
            AddModifier("体力消耗倍率", modifiers.StrengthCost, false);
            AddModifier("饱腹度消耗倍率", modifiers.FoodCost, false);
            AddModifier("口渴值消耗倍率", modifiers.DrinkCost, false);
            AddModifier("心情消耗倍率", modifiers.FeelingCost, false);
            AddModifier("健康消耗倍率", modifiers.HealthCost, false);
            AddModifier("金钱收益倍率", modifiers.Money, true);
            AddModifier("经验获取倍率", modifiers.Experience, true);
            AddModifier("好感度获取倍率", modifiers.Likability, true);
            AddModifier("体力／饱腹度／口渴值上限", limits.Strength, true, false);
            AddModifier("心情上限", limits.Feeling, true, false);
            if (efficiency != null)
                AddModifier("状态效率", Math.Round(mw.Main.WorkEfficiency, 2), true);

            foreach (Expander row in Rows.Children)
            {
                var effect = (Buff.Effect)row.DataContext!;
                if (ReferenceEquals(effect, efficiency) || !mw.Buff.IsActivityActive(effect.Activity)
                    || string.IsNullOrWhiteSpace(effect.EmptyString)) continue;
                bool hasValues = effect.Strength != 1 || effect.Food != 1 || effect.Drink != 1 || effect.Feeling != 1 || effect.Health != 1
                    || effect.StrengthCost != 1 || effect.FoodCost != 1 || effect.DrinkCost != 1 || effect.FeelingCost != 1 || effect.HealthCost != 1
                    || effect.Money != 1 || effect.Experience != 1 || effect.Likability != 1 || effect.Reward != 1
                    || effect.StrengthMax != 0 || effect.FeelingMax != 0;
                if (hasValues) continue;
                string label = string.IsNullOrWhiteSpace(effect.Name) ? effect.EmptyString
                    : $"{TranslateEffectText(effect.Name)}：{effect.EmptyString}";
                AddOverview(label, null, AccentResource(effect));
            }
            while (OverviewRows.Children.Count > overviewIndex)
                OverviewRows.Children.RemoveAt(OverviewRows.Children.Count - 1);

            EmptyText.Text = "当前无生效修改".Translate();
            EmptyText.IsVisible = overviewIndex == 0;
            return;
        }

        bool any = false;
        foreach (Expander row in Rows.Children)
        {
            var effect = (Buff.Effect)row.DataContext!;
            int type = effect.IsDebuff == true ? 2 : effect.IsDebuff == null ? 3 : 1;
            bool visible = category == 0 || category == type;
            row.IsVisible = visible;
            any |= visible;
        }
        EmptyText.Text = "暂无 Buff".Translate();
        EmptyText.IsVisible = !any;
    }

    private void Category_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true } button) return;
        category = int.Parse((string)button.Tag!);
        if (!IsInitialized) return;
        ListScroll.ScrollToHome();
        FilterRows();
        UpdateRemainingTime();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => popup.IsOpen = false;

    // 活动名称在当前活动标题和条目适用范围中共用，不推断效果的正负方向。
    private static string ActivityName(PetActivity activity)
    {
        var scope = activity & PetActivity.All;
        var name = new StringBuilder();
        if (scope == PetActivity.None) name.Append("无活动".Translate());
        else if (scope == PetActivity.All) name.Append("所有活动".Translate());
        else
        {
            void Add(PetActivity flag, string text)
            {
                if ((scope & flag) == 0) return;
                if (name.Length != 0) name.Append('／');
                name.Append(text.Translate());
            }
            Add(PetActivity.Idle, "空闲");
            Add(PetActivity.Sleep, "睡觉");
            Add(PetActivity.Study, "学习");
            Add(PetActivity.Work, "工作");
            Add(PetActivity.Play, "娱乐");
            Add(PetActivity.Travel, "旅行");
            Add(PetActivity.Other, "其他");
            Add(PetActivity.TakeItem, "使用物品");
        }
        return (activity & PetActivity.Schedule) == 0 ? name.ToString()
            : scope is PetActivity.None or PetActivity.All ? "日程表开启期间".Translate() : "日程表开启期间的{0}".Translate(name);
    }
}
