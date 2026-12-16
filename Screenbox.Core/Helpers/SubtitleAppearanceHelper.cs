using System;
using Screenbox.Core.Enums;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Maps UI selector indices cleanly to <see cref="SubtitleTextSizeOption"/> and <see cref="SubtitleStyleOption"/> values.
/// </summary>
public static class SubtitleAppearanceHelper
{
    public static int ToTextSizeIndex(SubtitleTextSizeOption size) => size switch
    {
        SubtitleTextSizeOption.Small => 0,
        SubtitleTextSizeOption.Large => 2,
        SubtitleTextSizeOption.ExtraLarge => 3,
        _ => 1
    };

    public static SubtitleTextSizeOption FromTextSizeIndex(int index) => index switch
    {
        0 => SubtitleTextSizeOption.Small,
        2 => SubtitleTextSizeOption.Large,
        3 => SubtitleTextSizeOption.ExtraLarge,
        _ => SubtitleTextSizeOption.Normal
    };

    public static int ToStyleIndex(SubtitleStyleOption style) =>
        Enum.IsDefined(typeof(SubtitleStyleOption), style) ? (int)style : 0;

    public static SubtitleStyleOption FromStyleIndex(int index) =>
        Enum.IsDefined(typeof(SubtitleStyleOption), index)
            ? (SubtitleStyleOption)index
            : SubtitleStyleOption.Default;
}
