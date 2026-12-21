/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;


namespace Unda22;

/// <summary>Keep the scene picker and exit action together at the top right of the display.</summary>
internal sealed partial class FullScreenControls : StackPanel
{
   /// <summary>Reuse the scene picker on the presentation display.</summary>
   internal FullScreenControls(Flyout picker)
   {
      HorizontalAlignment = HorizontalAlignment.Right;
      VerticalAlignment = VerticalAlignment.Top;
      Margin = new Thickness(24);
      Spacing = 8;
      Visuals.Flyout = picker;
      AutomationProperties.SetAutomationId(Visuals, "FullScreenVisuals");
      AutomationProperties.SetName(Visuals, "Visuals");
      AutomationProperties.SetAutomationId(Exit, "ExitVisuals");
      AutomationProperties.SetName(Exit, "Exit full screen");
      AutomationProperties.SetAcceleratorKey(Exit, "Esc");
      Children.Add(Visuals);
      Children.Add(Exit);
   }



   /// <summary>Reach the shared scene picker in full screen.</summary>
   internal Button Visuals { get; } = new() { Content = "Visuals  ⌄", HorizontalAlignment = HorizontalAlignment.Right };



   /// <summary>Leave presentation without ending playback.</summary>
   internal Button Exit { get; } = new()
   {
      Content = new TextBlock { Text = "Exit full screen   Esc", TextWrapping = TextWrapping.Wrap },
      HorizontalAlignment = HorizontalAlignment.Right
   };



   /// <summary>Follow the actual button templates and text scale, including changes while the scene is open.</summary>
   protected override Size MeasureOverride(Size availableSize)
   {
      Visuals.Measure(availableSize);
      Exit.Measure(availableSize);
      Orientation = Visuals.DesiredSize.Width + Spacing + Exit.DesiredSize.Width <= availableSize.Width
         ? Orientation.Horizontal : Orientation.Vertical;
      return base.MeasureOverride(availableSize);
   }
}
