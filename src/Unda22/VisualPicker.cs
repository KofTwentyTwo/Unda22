/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Graphics;


namespace Unda22;

/// <summary>One chooser for both windows. Commit an output independently of a visual style.</summary>
internal static class VisualPicker
{
   /// <summary>Build scene and display choices from the active selection.</summary>
   internal static Flyout Create(Func<(PlayerScene? Scene, DisplayArea? Area)> current, Action<PlayerScene?, DisplayArea?> apply)
   {
      // WinUI measures the presenter before Opening on repeat visits. Keep its size stable
      // and use its built-in scrolling so keyboard focus never crosses two scroll regions.
      const double MenuWidth = 272;
      const double MenuHeight = 304;
      var style = new Style(typeof(FlyoutPresenter));
      style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, MenuWidth));
      style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, MenuWidth));
      style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, MenuHeight));
      style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, MenuHeight));
      style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(10)));
      style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(16)));
      var menu = new Flyout { FlyoutPresenterStyle = style };
      menu.Opening += (_, _) =>
      {
         // Center the chooser if anchoring to the button would cut the usable height in half.
         menu.Placement = menu.Target.XamlRoot.Size.Height < 2 * MenuHeight ? FlyoutPlacementMode.Full : FlyoutPlacementMode.Top;
         (PlayerScene? selected, DisplayArea? target) = current();
         menu.Content = Options(selected, target, ConnectedDisplays(), (scene, area) =>
         {
            menu.Hide();
            apply(scene, area);
         });
      };
      menu.Closed += (_, _) => menu.Content = null;
      return menu;
   }



   /// <summary>Start with the active display. While off, choosing a display alone leaves playback untouched.</summary>
   internal static StackPanel Options(PlayerScene? selected, DisplayArea? target, DisplayArea[] areas, Action<PlayerScene?, DisplayArea?> apply)
   {
      var list = new StackPanel { Spacing = 4, Width = 232 };
      var location = new ComboBox
      {
         Header = "Show in",
         HorizontalAlignment = HorizontalAlignment.Stretch,
         SelectionChangedTrigger = ComboBoxSelectionChangedTrigger.Committed,
      };
      AutomationProperties.SetAutomationId(location, "VisualDestination");
      AutomationProperties.SetName(location, "Show in");
      location.Items.Add(new ComboBoxItem { Content = "In player" });
      int index = 0;
      for(int i = 0; i < areas.Length; ++i)
      {
         DisplayArea area = areas[i];
         string title = DisplayName(area, i, areas.Length);
         var item = new ComboBoxItem { Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap } };
         AutomationProperties.SetName(item, title);
         location.Items.Add(item);
         if(area.DisplayId.Value == target?.DisplayId.Value)
         {
            index = i + 1;
         }
      }
      location.SelectedIndex = index;
      location.SelectionChanged += (_, _) =>
      {
         if(selected is not null && location.SelectedIndex >= 0)
         {
            Choose(selected);
         }
      };
      list.Children.Add(location);
      list.Children.Add(new TextBlock { Text = "Visual", Margin = new Thickness(0, 10, 0, 2) });
      list.Children.Add(Option(selected, Choose, PlayerScene.BlueHour, "Blue Hour", "\uE8B9", "Eclipse over water, following the bass, plucks and lead"));
      list.Children.Add(Option(selected, Choose, PlayerScene.Spectrum, "Hi-Fi Spectrum", "\uE9D9", "24 frequency bands from bass to treble"));
      list.Children.Add(Option(selected, Choose, PlayerScene.StereoVu, "Stereo VU", "\uEC4A", "Twin analog meters for the left and right channels"));
      list.Children.Add(Option(selected, Choose, null, "Off", "\uED1A", "Keep listening without visuals"));
      return list;

      ////////////////////////////////////////////////
      // Apply the scene to the chosen destination. //
      ////////////////////////////////////////////////
      void Choose(PlayerScene? scene)
      {
         int choice = location.SelectedIndex;
         DisplayArea? destination = choice > 0 && scene.HasValue ? areas[choice - 1] : null;
         apply(scene, destination);
      }
   }



   /// <summary>Expose the active scene and make each alternative selectable.</summary>
   private static Button Option(PlayerScene? selected, Action<PlayerScene?> choose, PlayerScene? scene, string label, string glyph, string help)
   {
      var row = new Grid { ColumnSpacing = 10 };
      row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      row.ColumnDefinitions.Add(new ColumnDefinition());
      row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
      var title = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap };
      Grid.SetColumn(title, 1);
      row.Children.Add(title);
      if(scene == selected)
      {
         var check = new FontIcon { Glyph = "\uE73E", FontSize = 14 };
         Grid.SetColumn(check, 2);
         row.Children.Add(check);
      }
      var option = new Button
      {
         HorizontalAlignment = HorizontalAlignment.Stretch,
         HorizontalContentAlignment = HorizontalAlignment.Stretch,
         Content = row,
         Padding = new Thickness(10, 7, 10, 7),
      };
      AutomationProperties.SetAutomationId(option, "Visual" + (scene?.ToString() ?? "Off"));
      AutomationProperties.SetName(option, label);
      AutomationProperties.SetItemStatus(option, scene == selected ? "Selected" : string.Empty);
      AutomationProperties.SetHelpText(option, help);
      ToolTipService.SetToolTip(option, help);
      option.Click += (_, _) => choose(scene);
      return option;
   }



   /// <summary>Distinguish multiple screens in the destination list.</summary>
   private static string DisplayName(DisplayArea area, int index, int count)
   {
      if(count == 1)
      {
         return "Full screen";
      }
      RectInt32 bounds = area.OuterBounds;
      string primary = area.IsPrimary ? " · Primary" : string.Empty;
      return FormattableString.Invariant($"Full screen · Display {index + 1}{primary} · {bounds.Width} × {bounds.Height}");
   }



   /// <summary>Some WinRT vector views expose indexed access without a working enumerable projection.</summary>
   internal static DisplayArea[] ConnectedDisplays()
   {
      try
      {
         IReadOnlyList<DisplayArea> current = DisplayArea.FindAll();
         var copy = new DisplayArea[current.Count];
         for(int i = 0; i < copy.Length; ++i)
         {
            copy[i] = current[i];
         }
         return copy;
      }
      catch(Exception error) when(error is COMException or InvalidCastException)
      {
         return [DisplayArea.Primary];
      }
   }
}
