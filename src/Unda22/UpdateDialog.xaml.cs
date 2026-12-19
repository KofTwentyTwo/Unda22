/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Keep the version and decision readable while the actions stay in the dialog footer.</summary>
public sealed partial class UpdateDialog : ContentDialog
{
   /// <summary>Load the shared dialog layout before presenting an offer.</summary>
   internal UpdateDialog()
   {
      InitializeComponent();
   }



   /// <summary>Keep the dialog's accessible name in sync with its visible heading.</summary>
   internal void SetHeading(string title)
   {
      Heading.Text = title;
      AutomationProperties.SetName(this, title);
   }



   /// <summary>Start each new decision at the beginning, even if the listener scrolled through the previous one.</summary>
   internal void SetMessage(string text)
   {
      Description.Text = text;
      if(ReadingArea.VerticalOffset > 0)
      {
         ReadingArea.ChangeView(null, 0, null, disableAnimation: true);
      }
   }
}
