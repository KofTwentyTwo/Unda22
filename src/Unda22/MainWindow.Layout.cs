/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;


namespace Unda22;

/// <summary>Adapt the controls and artwork to available space and text scale.</summary>
public sealed partial class MainWindow
{
   /// <summary>Track the layout inputs that can move artwork within the player or its scroll viewport.</summary>
   [StructLayout(LayoutKind.Auto)]
   private readonly record struct Geometry(Vector3 ViewportOffset, Vector2 ViewportSize, Vector3 SurfaceOffset,
      Vector2 SurfaceSize, Vector3 ArtworkOffset, double Scroll, double Scale);



   /// <summary>Keep only value coordinates. Never retain XAML transforms across ticks.</summary>
   private sealed record Placement(Geometry Layout, Point Origin, Point Scroll);



   /// <summary>Last measurement for this embedded surface.</summary>
   private Placement? _placement;



   /// <summary>Avoid creating two native MatrixTransforms every 25 ms while the layout is stable.</summary>
   private Placement MeasurePlacement()
   {
      var layout = new Geometry(Viewport.ActualOffset, Viewport.ActualSize, Surface.ActualOffset,
         Surface.ActualSize, Artwork.ActualOffset, Viewport.VerticalOffset, Artwork.XamlRoot.RasterizationScale);
      if(_placement?.Layout != layout)
      {
         _placement = new Placement(layout, Artwork.TransformToVisual(PlayerRoot).TransformPoint(default),
            Artwork.TransformToVisual(Viewport).TransformPoint(default));
      }
      return _placement;
   }



   /// <summary>Reflow when either the available space or the measured text size changes.</summary>
   private void ObserveLayout()
   {
      if(!Model.HasEngine)
      {
         // Let the disabled transport use the same system brushes as the other unavailable actions.
         Transport.ClearValue(Control.BackgroundProperty);
         Transport.ClearValue(Control.ForegroundProperty);
      }
      PlayerRoot.SizeChanged += OnPlayerSizeChanged;
      Deck.SizeChanged += FitVolume;
      Details.SizeChanged += OnDetailsSizeChanged;
      Transport.SizeChanged += FitVolume;
      Readout.SizeChanged += FitVolume;
   }



   /// <summary>Use the actual client area in effective pixels, including during a monitor change.</summary>
   private void OnPlayerSizeChanged(object sender, SizeChangedEventArgs args)
   {
      ArrangePlayer(args.NewSize.Width, args.NewSize.Height);
   }



   /// <summary>Constrain the viewport itself so slider changes cannot shift a centered scroll extent.</summary>
   private void ArrangePlayer(double width, double height)
   {
      bool artwork = Artwork.Visibility == Visibility.Visible;
      bool beside = artwork && (width >= 920 || (width >= 760 && height < 600));
      bool split = !artwork && width >= 920;
      bool stacked = artwork && !beside;
      bool compact = height < (stacked ? 740 : 610) || width < 460;
      bool tight = height < (stacked ? 560 : 442);
      int inset = width < 460 ? 14 : compact ? 20 : 36;
      PlayerRoot.RowDefinitions[0].Height = new GridLength(tight ? 32 : 48);
      Viewport.Width = Math.Min(width, beside ? 1600 : split ? 1160 : 720);
      Surface.Margin = height < 380
         ? new Thickness(inset, 0, inset, 1)
         : new Thickness(inset, tight ? 2 : compact ? 6 : 16, inset, tight ? 4 : compact ? 14 : 28);
      double available = Math.Max(0, Viewport.Width - 2 * inset);
      Surface.ColumnSpacing = beside ? (width < 1024 ? 20 : 44) : 0;
      double left = beside ? Math.Max(0, Math.Floor((available - Surface.ColumnSpacing) * 0.56)) : 0;
      Surface.ColumnDefinitions[0].Width = new GridLength(left);
      Grid.SetColumnSpan(Artwork, beside ? 1 : 2);
      Grid.SetColumn(Details, beside ? 1 : 0);
      Grid.SetColumnSpan(Details, beside ? 1 : 2);
      Grid.SetRow(Details, beside ? 0 : 1);
      Artwork.Margin = new Thickness(0, 0, 0, beside ? 0 : tight ? 4 : 16);

      Details.ColumnSpacing = split ? 36 : 0;
      double titleWidth = split ? Math.Floor(available * 0.42) : 0;
      Details.ColumnDefinitions[0].Width = new GridLength(titleWidth);
      Grid.SetColumnSpan(Identity, split ? 1 : 2);
      Grid.SetColumnSpan(NotesPanel, split ? 1 : 2);
      Grid.SetColumnSpan(Controls, split ? 1 : 2);
      Grid.SetColumn(Controls, split ? 1 : 0);
      Grid.SetRow(Controls, split ? 0 : 2);
      Grid.SetRowSpan(Controls, split ? 2 : 1);
      double column = available - left - Surface.ColumnSpacing;
      ArrangeIdentity(split ? titleWidth : column, compact, tight, split);
      NotesPanel.Visibility = !Model.HasEngine || !ShowNotes || height < (stacked ? (width < 490 ? 432 : 400) : 382) ? Visibility.Collapsed : Visibility.Visible;
      NotesPanel.Margin = new Thickness(0, tight ? 4 : compact ? 8 : 16, 0, 0);
      ArrangeControls(column - titleWidth - Details.ColumnSpacing, compact, tight, split);
      FitArtwork(height);
   }



   /// <summary>On short windows put the set name and playback information alongside one another.</summary>
   private void ArrangeIdentity(double width, bool compact, bool tight, bool split)
   {
      bool across = tight && Readout.ActualWidth <= 45;
      Identity.ColumnDefinitions[0].Width = new GridLength(across ? Math.Floor(width * 0.46) : 0);
      Identity.RowSpacing = tight ? 1 : compact ? 3 : 5;
      Model.CompactMode = across;
      ModeMeasure.Text = across ? "LESS MELODY" : "LESS MELODY → DEEP FOCUS";
      Grid.SetColumnSpan(ModeRow, across ? 1 : 2);
      Grid.SetColumnSpan(Heading, across ? 1 : 2);
      Grid.SetColumn(MetadataRow, across ? 1 : 0);
      Grid.SetColumnSpan(MetadataRow, across ? 1 : 2);
      Grid.SetRow(MetadataRow, across ? 0 : 2);
      Grid.SetColumn(StatusRow, across ? 1 : 0);
      Grid.SetColumnSpan(StatusRow, across ? 1 : 2);
      Grid.SetRow(StatusRow, across ? 1 : 3);
      MetadataRow.Spacing = across ? 6 : 14;
      MetadataRow.Margin = new Thickness(0, tight ? 0 : 3, 0, 0);
      Heading.FontSize = across ? Math.Clamp(width / 13, 22, PlayerRoot.ActualHeight < 380 ? 22 : 32) : split ? Math.Clamp(width / 7, 46, 68) : compact ? 34 : 51;
      StatusRow.Margin = new Thickness(0, compact ? 2 : 13, 0, 0);
   }



   /// <summary>Use one row of actions when short windows have space for all four labels.</summary>
   private void ArrangeControls(double width, bool compact, bool tight, bool split)
   {
      bool single = compact && width >= 448 && Readout.ActualWidth <= 45;
      bool shortWindow = PlayerRoot.ActualHeight < 380;
      QuitButton.Height = shortWindow ? 30 : 34;
      int vertical = shortWindow ? 2 : 5;
      Thickness padding = new(6, vertical, 6, vertical);
      StayButton.Padding = MoveButton.Padding = VisualsButton.Padding = SettingsButton.Padding = padding;
      Controls.ColumnSpacing = single ? 8 : 0;
      Controls.ColumnDefinitions[0].Width = new GridLength(single ? Math.Floor((width - 8) / 2) : 0);
      Grid.SetColumnSpan(Actions, single ? 1 : 2);
      Grid.SetColumn(Options, single ? 1 : 0);
      Grid.SetRow(Options, single ? 0 : 1);
      Grid.SetColumnSpan(Options, single ? 1 : 2);
      Actions.ColumnSpacing = Options.ColumnSpacing = compact ? 6 : 10;
      Options.Margin = new Thickness(0, single ? 0 : tight ? 4 : 8, 0, 0);
      Controls.Margin = new Thickness(0, split ? 0 : tight ? 4 : compact ? 10 : 24, 0, 0);
      Divider.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
      Deck.Margin = Divider.Visibility == Visibility.Collapsed ? new Thickness(0, 4, 0, 0) : default;
      OutputGlyph.Visibility = width < 360 ? Visibility.Collapsed : Visibility.Visible;
      FormatLine.ColumnSpacing = width < 360 ? 2 : 9;
      Divider.Margin = tight ? new Thickness(0, 5, 0, 5) : compact ? new Thickness(0, 10, 0, 10) : new Thickness(0, 22, 0, 20);
      FormatLine.Margin = new Thickness(0, compact ? 1 : 13, 0, 0);
      Eye.Visibility = Gear.Visibility = width < (single ? 530 : 390) ? Visibility.Collapsed : Visibility.Visible;
      Disclosure.Visibility = Readout.ActualWidth > 45 && width < 420 ? Visibility.Collapsed : Visibility.Visible;
      Deck.ColumnSpacing = Gain.ColumnSpacing = compact ? 4 : 10;
      Transport.MinWidth = compact ? 105 : 128;
      Transport.MinHeight = compact ? 44 : 52;
   }



   /// <summary>Recompute remaining artwork space after the details reflow.</summary>
   private void OnDetailsSizeChanged(object sender, SizeChangedEventArgs args) => FitArtwork(PlayerRoot.ActualHeight);



   /// <summary>Use the measured controls as the height budget. Keep artwork separate from their auto-sized rows.</summary>
   private void FitArtwork(double height)
   {
      if(Artwork.Visibility != Visibility.Visible)
      {
         return;
      }
      bool beside = Grid.GetColumn(Details) == 1;
      double remaining = height - PlayerRoot.RowDefinitions[0].Height.Value - Surface.Margin.Top - Surface.Margin.Bottom;
      double width = beside ? Surface.ColumnDefinitions[0].Width.Value : Viewport.Width - Surface.Margin.Left - Surface.Margin.Right;
      double capacity = remaining - (beside ? 0 : Details.ActualHeight + Artwork.Margin.Bottom);
      // Allow both VU faces to stack in portrait layouts when the controls leave enough room.
      Artwork.Height = Math.Max(90, Math.Floor(Math.Min(width * 1.32, capacity - 3)));
   }



   /// <summary>Keep a usable slider when enlarged labels compete for the same row.</summary>
   private void FitVolume(object sender, SizeChangedEventArgs args)
   {
      if(ReferenceEquals(sender, Readout) && (args.PreviousSize.Width > 45) != (args.NewSize.Width > 45))
      {
         ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
      }
      const int MuteWidth = 40;
      const int MinimumSliderWidth = 76;
      double required = Transport.ActualWidth + MuteWidth + Readout.ActualWidth + 3 * Deck.ColumnSpacing + MinimumSliderWidth;
      bool stacked = Deck.ActualWidth < required;
      if(stacked == (Grid.GetRow(Gain) == 1))
      {
         return;
      }
      Grid.SetRow(Gain, stacked ? 1 : 0);
      Grid.SetColumn(Gain, stacked ? 0 : 1);
      Grid.SetColumnSpan(Gain, stacked ? 2 : 1);
      Gain.Margin = stacked ? new Thickness(0, 6, 0, 0) : new Thickness(0);
   }
}
