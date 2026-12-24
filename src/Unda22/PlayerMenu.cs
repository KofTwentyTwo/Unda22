/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;


namespace Unda22;

/// <summary>Keep the native Settings and tray menus readable on compact displays.</summary>
internal static class PlayerMenu
{
   /// <summary>Offer direct mode selection without changing the separate hold or move request.</summary>
   internal static MenuFlyout Listening(PlayerViewModel model)
   {
      MenuFlyout menu = Create();
      AddMode("Flow", PhraseRequest.ModeFlow);
      AddMode("Deep Focus", PhraseRequest.ModeDeepFocus);
      AddMode("Less melody", PhraseRequest.ModeLessMelody);
      return menu;

      ///////////////////////////////////////////////////////////////
      // Read the selected mode only when opening the flyout.      //
      ///////////////////////////////////////////////////////////////
      void AddMode(string title, PhraseRequest mode)
      {
         var option = new RadioMenuFlyoutItem { Text = title, GroupName = "ListeningMode" };
         menu.Opening += (_, _) => option.IsChecked = model.SelectedMode == mode;
         option.Click += (_, _) =>
         {
            if(model.SelectedMode != mode)
            {
               model.SetMode(mode);
            }
         };
         menu.Items.Add(option);
      }
   }



   /// <summary>Create a flyout that can adapt to the current display.</summary>
   internal static MenuFlyout Create()
   {
      var menu = new MenuFlyout { MenuFlyoutPresenterStyle = (Style)Application.Current.Resources["SettingsPresenter"] };
      menu.Opened += (_, _) => Arrange(menu);
      menu.Closing += (_, _) => ResetScroll(menu.Items[0]);
      return menu;
   }



   /// <summary>Fit the presenter after its visual tree is available.</summary>
   private static void Arrange(MenuFlyout menu)
   {
      foreach(MenuFlyoutItemBase command in menu.Items)
      {
         if(command.Visibility == Visibility.Visible && command is not MenuFlyoutSeparator)
         {
            WrapLabels(command);
         }
      }
   }



   /// <summary>Reset the view before WinUI detaches the menu and restores focus to its first command.</summary>
   private static void ResetScroll(MenuFlyoutItemBase first)
   {
      for(DependencyObject? parent = first; parent is not null and not MenuFlyoutPresenter; parent = VisualTreeHelper.GetParent(parent))
      {
         if(parent is ScrollViewer scroll)
         {
            scroll.ChangeView(null, 0, null, disableAnimation: true);
            return;
         }
      }
   }



   /// <summary>Allow long menu labels to wrap at larger text scales.</summary>
   private static void WrapLabels(DependencyObject parent)
   {
      for(int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); ++i)
      {
         DependencyObject child = VisualTreeHelper.GetChild(parent, i);
         if(child is TextBlock text)
         {
            text.TextWrapping = TextWrapping.Wrap;
         }
         else if(child is not IconElement)
         {
            WrapLabels(child);
         }
      }
   }
}
