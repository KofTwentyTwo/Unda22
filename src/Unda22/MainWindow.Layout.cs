/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

public sealed partial class MainWindow
{
   /// <summary>Reflow when either the available space or the measured text size changes.</summary>
   private void ObserveLayout()
   {
      PlayerRoot.SizeChanged += OnPlayerSizeChanged;
      Deck.SizeChanged += FitVolume;
      NotesPanel.SizeChanged += OnNotesSizeChanged;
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
      bool compact = width < 460 || height < 420;
      bool wide = width >= 920;
      bool split = wide && !artwork;
      int inset = compact ? 16 : 36;
      Viewport.Width = Math.Min(width, wide ? (artwork ? 1600 : 1160) : 720);
      Surface.Margin = new Thickness(inset, compact ? 2 : 16, inset, compact ? 12 : 28);
      double available = Viewport.Width - 2 * inset;
      double left = wide ? Math.Floor(available * (artwork ? 0.55 : 0.42)) : 0;
      Surface.ColumnDefinitions[0].Width = new GridLength(left);
      Surface.ColumnSpacing = wide ? 44 : 0;
      Grid.SetColumnSpan(Artwork, wide ? 1 : 2);
      Grid.SetRowSpan(Artwork, wide ? 4 : 1);
      Artwork.Height = wide ? Math.Clamp(left * 0.88, 320, Math.Max(320, height - 120)) : Math.Clamp(available * 0.5, 132, 280);
      Artwork.Margin = new Thickness(0, 0, 0, wide ? 0 : 16);
      Grid.SetColumn(Identity, wide && artwork ? 1 : 0);
      Grid.SetColumnSpan(Identity, wide ? 1 : 2);
      Grid.SetColumn(Controls, wide ? 1 : 0);
      Grid.SetColumnSpan(Controls, wide ? 1 : 2);
      Grid.SetColumn(NotesPanel, wide && artwork ? 1 : 0);
      Grid.SetColumnSpan(NotesPanel, wide ? 1 : 2);
      Grid.SetRow(Controls, split ? 1 : 3);
      Grid.SetRowSpan(Controls, split ? 2 : 1);
      PlaceNotes(height);
      Controls.Margin = new Thickness(0, split ? 0 : compact ? 10 : 24, 0, 0);
      Heading.FontSize = split ? Math.Clamp(width / 18, 50, 76) : compact ? 34 : 51;
      Feedback.Margin = new Thickness(0, compact ? 2 : 13, 0, 0);
      Divider.Margin = compact ? new Thickness(0, 10, 0, 10) : new Thickness(0, 22, 0, 20);
      FormatLine.Margin = compact ? new Thickness(0, 1, 0, -7) : new Thickness(0, 13, 0, -7);
      Eye.Visibility = Gear.Visibility = width < 390 ? Visibility.Collapsed : Visibility.Visible;
      Deck.ColumnSpacing = Gain.ColumnSpacing = compact ? 4 : 10;
      Transport.MinWidth = compact ? 105 : 128;
      Transport.MinHeight = compact ? 44 : 52;
   }



   private void OnNotesSizeChanged(object sender, SizeChangedEventArgs args) => PlaceNotes(PlayerRoot.ActualHeight);



   /// <summary>Keep the deck in view at short heights and move wrapped notes before it at large text sizes.</summary>
   private void PlaceNotes(double height)
   {
      bool tail = height < 400 && PlayerRoot.ActualWidth < 920 && NotesPanel.ActualHeight <= 68;
      Grid.SetRow(NotesPanel, tail ? 3 : 2);
      if(Grid.GetRow(Controls) != 1)
      {
         Grid.SetRow(Controls, tail ? 2 : 3);
      }
   }



   /// <summary>Keep a usable slider when enlarged labels compete for the same row.</summary>
   private void FitVolume(object sender, SizeChangedEventArgs args)
   {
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
