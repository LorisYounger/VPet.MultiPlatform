using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using VPet_Simulator.Unified.Services;

namespace VPet_Simulator.Core.MutiPlatform.Display;

/// <summary>
/// MessageBar.xaml 的交互逻辑
/// </summary>
/// <remarks>语音剩余时间由语音 MOD 提供，VoiceRules 判断何时收起消息。Show 在 UI 线程创建和更新控件。</remarks>
public partial class MessageBar : UserControl, IDisposable, IMassageBar
{
    public Control This => this;
    private readonly Main m;
    public MessageBar(Main m)
    {
        InitializeComponent();
        EndTimer.Tick += EndTimer_Elapsed;
        ShowTimer.Tick += ShowTimer_Elapsed;
        CloseTimer.Tick += CloseTimer_Elapsed;
        this.m = m;
    }

    private readonly DispatcherTimer ShowTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer EndTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer CloseTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private int timeleft;
    private int endAnimTicks;
    private string? graphName;
    private string text = "";
    private int shown;
    private readonly Queue<string> pendingText = new();
    private SayInfoWithStream? stream;
    private Action<(string fullText, string changedText)>? onUpdate;
    private Action<string>? onFinish;
    public event Action? EndAction;

    private void CloseTimer_Elapsed(object? sender, EventArgs e)
    {
        if (Opacity > 0.05)
        {
            Opacity -= 0.02;
            return;
        }
        CloseTimer.Stop();
        Opacity = 1;
        IsVisible = false;
        MessageBoxContent.Children.Clear();
        EndAction?.Invoke();
    }

    private void ShowTimer_Elapsed(object? sender, EventArgs e)
    {
        if (shown < text.Length)
        {
            shown = Math.Min(shown + 2, text.Length);
            TText.Text = text[..shown];
            return;
        }
        if (pendingText.TryDequeue(out var next))
        {
            TText.Text = next;
            return;
        }
        if (stream != null || VoiceRules.ShouldHoldBubble(m.PlayingVoice, m.VoiceRemaining))
            return;

        ShowTimer.Stop();
        // 文字全部显示后再保留 8 × 200 ms 的说话动作。
        endAnimTicks = 8;
        EndTimer.Start();
    }

    private void EndTimer_Elapsed(object? sender, EventArgs e)
    {
        if (endAnimTicks > 0 && --endAnimTicks == 0)
            EndSayAnimation();
        if (--timeleft <= 0)
        {
            EndTimer.Stop();
            CloseTimer.Start();
        }
    }

    private void EndSayAnimation()
    {
        if (m.DisplayType is { } display && display.Animat != GraphInfo.AnimatType.C_End
            && (display.Type == GraphInfo.GraphType.Say || string.Equals(display.Name, graphName, StringComparison.OrdinalIgnoreCase)))
            m.DisplayCEndtoNomal(display.Name);
    }

    private void DetachStream()
    {
        if (stream == null) return;
        stream.Event_Update -= onUpdate;
        stream.Event_Finish -= onFinish;
        stream = null;
        onUpdate = null;
        onFinish = null;
    }

    private void BeginMessage(string name, string? graph, Control? content, string? desc)
    {
        ResetMessage();
        if (m.UIGrid.Children.IndexOf(this) != m.UIGrid.Children.Count - 1)
            ZIndex = m.UIGrid.Children.Count - 1;
        MessageBoxContent.Children.Clear();
        TText.Text = "";
        LName.Content = name;
        IsVisible = true;
        Opacity = .8;
        graphName = graph;
        content ??= BuildDescription(desc);
        if (content != null)
            MessageBoxContent.Children.Add(content);
        ShowTimer.Start();
    }

    public void Show(string name, string text, string? graphName = null, Control? msgContent = null, string? desc = null)
    {
        Dispatcher.Invoke(() =>
        {
            BeginMessage(name, graphName, msgContent, desc);
            this.text = text;
            timeleft = Function.ComCheck(text) * 10 + 20;
        });
    }

    public void Show(string name, SayInfoWithStream sayInfoWithStream)
    {
        Dispatcher.Invoke(() =>
        {
            BeginMessage(name, sayInfoWithStream.GraphName, sayInfoWithStream.MsgContent, sayInfoWithStream.Desc);
            stream = sayInfoWithStream;
            // 更新和结束按到达顺序入队，换消息后丢弃旧流已投递的回调。
            onUpdate = data => Dispatcher.Post(() =>
            {
                if (stream == sayInfoWithStream)
                    pendingText.Enqueue(data.fullText);
            });
            onFinish = fullText => Dispatcher.Post(() =>
            {
                if (stream != sayInfoWithStream) return;
                DetachStream();
                timeleft = Function.ComCheck(fullText) * 5 + 10;
            });
            stream.Event_Update += onUpdate;
            stream.Event_Finish += onFinish;
            var current = stream.CurrentText.ToString();
            TText.Text = current;
            if (stream.IsFinishGen)
                onFinish(current);
        });
    }

    /// <summary>
    /// 把说话的描述做成右对齐的小字 (Windows 版是调用方现场 new 的那个 TextBlock)
    /// </summary>
    internal static Control? BuildDescription(string? desc)
    {
        if (string.IsNullOrWhiteSpace(desc))
            return null;
        var tb = new TextBlock()
        {
            Text = desc,
            FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        ToolTip.SetTip(tb, desc);
        return tb;
    }
    private void ResetMessage()
    {
        ShowTimer.Stop();
        EndTimer.Stop();
        CloseTimer.Stop();
        DetachStream();
        pendingText.Clear();
        text = "";
        shown = endAnimTicks = 0;
    }

    public void Border_MouseEnter(object? sender, PointerEventArgs? e)
    {
        EndTimer.Stop();
        CloseTimer.Stop();
        this.Opacity = .8;
    }

    public void Border_MouseLeave(object? sender, PointerEventArgs? e)
    {
        if (!ShowTimer.IsEnabled && IsVisible)
            EndTimer.Start();
    }

    private void UserControl_MouseDoubleClick(object? sender, TappedEventArgs e)
    {
        ForceClose();
    }
    /// <summary>
    /// 强制关闭
    /// </summary>
    public void ForceClose()
    {
        Dispatcher.Invoke(() =>
        {
            ResetMessage();
            IsVisible = false;
            MessageBoxContent.Children.Clear();
            EndSayAnimation();
        });
        EndAction?.Invoke();
    }

    public void Dispose() => ResetMessage();

    public void SetPlaceIN()
    {
        this.Height = 500;
        BorderMain.VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(0);
    }
    public void SetPlaceOUT()
    {
        this.Height = double.NaN;
        BorderMain.VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 500, 0, 0);
    }

    private void MenuItemCopy_Click(object? sender, RoutedEventArgs e)
    {
        //跨平台: 剪贴板挂在窗口上, 是异步的
        _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(TText.Text ?? "");
    }

    private void MenuItemClose_Click(object? sender, RoutedEventArgs e)
    {
        ForceClose();
    }

    private void ContextMenu_Opened(object? sender, RoutedEventArgs e) => Border_MouseEnter(null, null);

    private void ContextMenu_Closed(object? sender, RoutedEventArgs e) => Border_MouseLeave(null, null);

    private void TText_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        sv.ScrollToEnd();
    }
}
