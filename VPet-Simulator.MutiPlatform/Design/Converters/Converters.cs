using Avalonia.Data.Converters;
using LinePutScript.Localization;
using System;
using System.Globalization;
using VPet_Simulator.Windows.Interface;

namespace VPet_Simulator.MutiPlatform
{
    /// <summary>
    /// 对应 Panuon 的 pu:Converters 里用到的那几个: XAML 里 {x:Static pu:Converters.X} 换成 {x:Static local:Converters.X}
    /// </summary>
    /// TrueToCollapse / FalseToCollapse 不在这里: Avalonia 的可见性是 bool, 绑定写 IsVisible="{Binding !X}" 即可
    public static class Converters
    {
        public static readonly IValueConverter DoublePlusConverter = new FuncValueConverter<double, object?, double>((v, p) => v + Number(p));
        public static readonly IValueConverter DoubleMinusConverter = new FuncValueConverter<double, object?, double>((v, p) => v - Number(p));
        public static readonly IValueConverter DoubleDivideByConverter = new FuncValueConverter<double, object?, double>((v, p) => v / Number(p));
        public static readonly IValueConverter TrueToFalseConverter = new FuncValueConverter<bool, bool>(v => !v);
        public static readonly IValueConverter FoodUseIconConverter = new FuncValueConverter<Food.FoodType, string>(t => t switch
        {
            Food.FoodType.Meal => "\uF082",
            Food.FoodType.Drink => "\uEC06",
            Food.FoodType.Drug => "\uEB37",
            Food.FoodType.Gift => "\uEDB9",
            Food.FoodType.Snack => "\uF67C",
            Food.FoodType.Functional => "\uED9F",
            _ => "\uEC0A",
        });
        public static readonly IValueConverter FoodUseTextConverter = new FuncValueConverter<Food.FoodType, string>(t => t switch
        {
            Food.FoodType.Meal => "食用".Translate(),
            Food.FoodType.Drink => "饮用".Translate(),
            Food.FoodType.Drug => "服用".Translate(),
            Food.FoodType.Gift => "赠送".Translate(),
            Food.FoodType.Snack => "食用".Translate(),
            _ => "使用".Translate(),
        });

        private static double Number(object? parameter)
            => parameter == null ? 0 : System.Convert.ToDouble(parameter, CultureInfo.InvariantCulture);
    }
}
