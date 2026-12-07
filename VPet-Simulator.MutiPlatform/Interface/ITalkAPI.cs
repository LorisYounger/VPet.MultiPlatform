using Avalonia.Controls;

namespace VPet_Simulator.Windows.Interface
{
    public interface ITalkAPI
    {
        /// <summary>
        /// 显示的窗口
        /// </summary>
        Control This { get; }

        /// <summary>
        /// 该聊天接口名字
        /// </summary>
        string APIName { get; }
        /// <summary>
        /// 聊天设置
        /// </summary>
        void Setting();

        /// <summary>
        /// 可选：接管普通点击台词展示（返回 true 表示已由当前聊天插件处理）
        /// </summary>
        bool TrySayClick(string text, string? desc) => false;
    }
}
