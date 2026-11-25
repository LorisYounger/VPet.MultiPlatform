using System;
using System.Collections.Generic;
using System.Diagnostics;
using VPet_Simulator.Core;

namespace VPet_Simulator.Windows.Interface
{
    /// <summary>
    /// 与界面无关的那半扩展方法
    /// </summary>
    /// 这些方法只碰数字和字符串, 两个平台都要用. 留在 Windows 那半的是要 Work
    /// 类型的那几个(Work 在 Core.dll 和 Base.dll 里是两个类型)。
    public static partial class ExtensionFunction
    {
        /// <summary>
        /// 求幂(带符号)
        /// </summary>
        public static double MathPow(double value, double pow)
        {
            return Math.Pow(Math.Abs(value), pow) * Math.Sign(value);
        }

        /// <summary>
        /// 把食物的数值变成一段给玩家看的描述
        /// </summary>
        /// 只列不为零的那几项 —— 一份饮料把"饱腹度"也列出来只是噪音
        public static string FoodToDescription(this IFood food)
        {
            var lines = new List<string>();
            void Add(string label, double value, double exponent)
            {
                if (value != 0)
                    lines.Add(label.Translate() + ValueToPlusPlus(value, exponent, 5));
            }

            Add("经验值", food.Exp, 1.0 / 4);
            Add("饱腹度", food.StrengthFood, 1.0 / 2);
            Add("口渴度", food.StrengthDrink, 1 / 2.5);
            Add("体力", food.Strength, 1.0 / 4);
            Add("心情", food.Feeling, 1.0 / 3);
            Add("健康", food.Health, 1);
            Add("好感度", food.Likability, 1.5);
            return string.Join("\n", lines);
        }

        /// <summary>
        /// 把值变成++
        /// </summary>
        /// <param name="value">值</param>
        /// <param name="magnification">指数</param>
        /// <returns></returns>
        public static string ValueToPlusPlus(double value, double magnification, int max = 10)
        {
            int v = (int)Math.Abs(value);
            v = (int)(magnification == 1.0 / 3 ? Math.Cbrt(v) : Math.Pow(v, magnification));
            v = Math.Min(Math.Max(v, 0), max);
            return new string(value < 0 ? '-' : '+', v);
        }

        /// <summary>
        /// 启动URL
        /// </summary>
        /// UseShellExecute 在三个平台上都能用(Linux 走 xdg-open, macOS 走 open),
        /// 所以主路径是共通的. 只有兜底那一步要分平台 —— 原来写死的 explorer.exe
        /// 在非 Windows 上必定失败。
        public static void StartURL(string url)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                };
                Process.Start(psi);
            }
            catch
            {
                try
                {
                    ProcessStartInfo startInfo = new ProcessStartInfo();
                    startInfo.FileName = FallbackOpener();
                    startInfo.UseShellExecute = false;
                    startInfo.Arguments = url;
                    Process.Start(startInfo);
                }
                catch
                {
                    // 连兜底都不行就算了: 打不开一个链接不该让程序崩掉
                }
            }
        }

        /// <summary>
        /// 各平台用来打开链接的那个程序
        /// </summary>
        private static string FallbackOpener()
        {
            if (OperatingSystem.IsWindows())
                return "explorer.exe";
            if (OperatingSystem.IsMacOS())
                return "open";
            return "xdg-open";
        }
    }
}
