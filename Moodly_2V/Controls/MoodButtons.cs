using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls;
using Moodly_2V.Services;

namespace Moodly_2V.Controls;

/// <summary>
/// Вспомогательные методы для кнопок настроения на главной странице.
/// Каждая кнопка создаётся в XAML с Clicked="MoodButton_Clicked".
/// Здесь живёт только оформление: собственный оттенок каждой эмоции,
/// подсветка выбранной и масштаб через Motion.
/// </summary>
public static class MoodButtons
{
    // Each mood keeps its own tint; neutral ones share the plain chip colour.
    // Light tints are deliberately darker than the white card, otherwise the
    // round chips visually vanish on the light theme.
    static readonly Dictionary<string, (Color Light, Color Dark)> BaseTints = new()
    {
        ["😕"] = (Color.FromArgb("#FFE0C7"), Color.FromArgb("#2A2018")),
        ["😢"] = (Color.FromArgb("#F9D6D6"), Color.FromArgb("#2A1E26")),
        ["😴"] = (Color.FromArgb("#D4E2FB"), Color.FromArgb("#1E2638")),
    };

    static readonly (Color Light, Color Dark) Neutral =
        (Color.FromArgb("#E4E7F2"), Color.FromArgb("#1E2638"));

    // Selected chip: stronger than the plain tint in both themes.
    static readonly (Color Light, Color Dark) Selected =
        (Color.FromArgb("#D9D7FF"), Color.FromArgb("#212850"));

    static bool IsDark => Application.Current?.RequestedTheme == AppTheme.Dark;

    /// <summary>Подготавливает кнопку: фидбек нажатия и её собственный оттенок.</summary>
    public static void Prepare(Button button)
    {
        if (button == null) return;
        Motion.AttachPressFeedback(button);

        // A thin outline guarantees the circle is visible in every theme,
        // even where the fill tint is subtle.
        if (button.BorderWidth <= 0)
        {
            button.BorderWidth = 1;
            Theme.BindColor(button, Button.BorderColorProperty,
                Theme.LineLight, Theme.LineDark);
        }

        ApplyTint(button, selected: false);
    }

    /// <summary>Переключает кнопку между выбранным и обычным состоянием.</summary>
    public static void SetSelected(Button button, bool isSelected)
    {
        if (button == null) return;
        ApplyTint(button, isSelected);
        Motion.SetRestScale(button, isSelected ? 1.08 : 1.0);
    }

    /// <summary>Снимает выделение со всех кнопок ряда.</summary>
    public static void ClearAll(Layout row)
    {
        if (row == null) return;
        foreach (var child in row.Children)
            if (child is Button button)
                SetSelected(button, false);
    }

    /// <summary>
    /// Перекрашивает ряд под текущую тему. Нужно после смены оформления:
    /// оттенки назначаются напрямую и сами на тему не реагируют.
    /// </summary>
    public static void RefreshTints(Layout row, string? selectedText)
    {
        if (row == null) return;
        foreach (var child in row.Children)
            if (child is Button button)
                ApplyTint(button, string.Equals(button.Text, selectedText, StringComparison.Ordinal));
    }

    static void ApplyTint(Button button, bool selected)
    {
        var tint = BaseTints.TryGetValue(button.Text ?? string.Empty, out var custom) ? custom : Neutral;
        var sel = Selected;

        button.BackgroundColor = selected
            ? (IsDark ? sel.Dark : sel.Light)
            : (IsDark ? tint.Dark : tint.Light);
    }
}


