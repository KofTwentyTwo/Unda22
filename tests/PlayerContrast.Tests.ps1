# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Windows player contrast' {
   BeforeAll {
      $views = foreach($name in 'MainWindow', 'MiniPlayer', 'PlayerTheme', 'TransportTheme')
      {
         [xml]$view = Get-Content -LiteralPath "$PSScriptRoot/../src/Unda22/$name.xaml" -Raw
         $view.DocumentElement.OuterXml
      }
      [xml]$player = "<views>$($views -join '')</views>"
      $brushes = @{}
      foreach($theme in 'Default', 'Light', 'HighContrast')
      {
         $brushes[$theme] = @{}
         foreach($brush in $player.SelectNodes("//*[local-name()='ResourceDictionary' and @*[local-name()='Key']='$theme']/*[local-name()='SolidColorBrush']"))
         {
            $brushes[$theme].Add($brush.Key, $brush.Color)
         }
      }

      <#
      .SYNOPSIS
      Convert an opaque sRGB brush to relative luminance.
      #>
      function Get-RelativeLuminance
      {
         param([string]$Color)

         if($Color -cnotmatch '^#[0-9a-fA-F]{6}$') { throw "Expected opaque sRGB color, found '$Color'." }
         $rgb = foreach($offset in 1, 3, 5)
         {
            $value = [Convert]::ToInt32($Color.Substring($offset, 2), 16) / 255.0
            if($value -le 0.04045) { $value / 12.92 } else { [Math]::Pow(($value + 0.055) / 1.055, 2.4) }
         }
         0.2126 * $rgb[0] + 0.7152 * $rgb[1] + 0.0722 * $rgb[2]
      }

      <#
      .SYNOPSIS
      Measure the lighter to darker luminance ratio without rounding.
      #>
      function Measure-Contrast
      {
         param([string]$Foreground, [string]$Background)

         $first = Get-RelativeLuminance $Foreground
         $second = Get-RelativeLuminance $Background
         ([Math]::Max($first, $second) + 0.05) / ([Math]::Min($first, $second) + 0.05)
      }
   }

   It 'keeps custom colors in paired theme dictionaries and lets button icons inherit state changes' {
      $attributes = $player.SelectNodes('//@Foreground | //@Background | //@Stroke | //*[local-name()="Setter" and @Property="Background"]/@Value').Value
      foreach($value in $attributes)
      {
         $value | Should -Match '^(Transparent|\{ThemeResource \w+\})$'
      }
      $player.SelectNodes("//*[local-name()='Button']//*[local-name()='FontIcon']/@Foreground").Count | Should -Be 0
      $player.SelectNodes("//*[local-name()='SolidColorBrush']").Count | Should -Be (3 * $brushes.Default.Count)
      @($brushes.Light.Keys | Sort-Object) | Should -BeExactly @($brushes.Default.Keys | Sort-Object)
      @($brushes.HighContrast.Keys | Sort-Object) | Should -BeExactly @($brushes.Default.Keys | Sort-Object)
      foreach($key in $brushes.Default.Keys)
      {
         if($key -notlike 'Button*' -and $key -notlike 'Slider*') { $attributes | Should -Contain "{ThemeResource $key}" }
      }
      foreach($color in $brushes.HighContrast.Values) { $color | Should -Match '^\{ThemeResource SystemColor\w+Color\}$' }
   }

   It 'pairs window text with the surface and button labels with the button face' {
      $brushes.HighContrast.PlayerSurface | Should -BeExactly '{ThemeResource SystemColorWindowColor}'
      foreach($key in 'PlayerText', 'BrandMark', 'Emphasis', 'Metadata', 'Separator', 'StatusText', 'VolumeText', 'QualityText', 'OutputIcon')
      {
         $brushes.HighContrast[$key] | Should -BeExactly '{ThemeResource SystemColorWindowTextColor}' -Because $key
         Measure-Contrast $brushes.Default[$key] $brushes.Default.PlayerSurface | Should -BeGreaterOrEqual 4.5 -Because $key
         Measure-Contrast $brushes.Light[$key] $brushes.Light.PlayerSurface | Should -BeGreaterOrEqual 4.5 -Because $key
      }
      $brushes.HighContrast.IconSurface | Should -BeExactly '{ThemeResource SystemColorButtonFaceColor}'
      foreach($key in 'IconText', 'MuteText')
      {
         $brushes.HighContrast[$key] | Should -BeExactly '{ThemeResource SystemColorButtonTextColor}' -Because $key
         Measure-Contrast $brushes.Default[$key] $brushes.Default.PlayerSurface | Should -BeGreaterOrEqual 3 -Because $key
         Measure-Contrast $brushes.Light[$key] $brushes.Light.PlayerSurface | Should -BeGreaterOrEqual 3 -Because $key
      }
   }

   It 'keeps the primary action legible in <State>' -ForEach @(
      @{ State = 'normal'; Ink = 'PlayText'; Fill = 'PlayFill' }
      @{ State = 'hover'; Ink = 'ButtonForegroundPointerOver'; Fill = 'ButtonBackgroundPointerOver' }
      @{ State = 'pressed'; Ink = 'ButtonForegroundPressed'; Fill = 'ButtonBackgroundPressed' }
   ) {
      $highlight = '{ThemeResource SystemColorHighlightColor}'
      $label = '{ThemeResource SystemColorHighlightTextColor}'
      $brushes.HighContrast[$Ink] | Should -BeExactly ($State -eq 'normal' ? $label : $highlight)
      $brushes.HighContrast[$Fill] | Should -BeExactly ($State -eq 'normal' ? $highlight : $label)
      Measure-Contrast $brushes.Default[$Ink] $brushes.Default[$Fill] | Should -BeGreaterOrEqual 4.5
      Measure-Contrast $brushes.Light[$Ink] $brushes.Light[$Fill] | Should -BeGreaterOrEqual 4.5
      Measure-Contrast $brushes.Default[$Fill] $brushes.Default.PlayerSurface | Should -BeGreaterOrEqual 3
      Measure-Contrast $brushes.Light[$Fill] $brushes.Light.PlayerSurface | Should -BeGreaterOrEqual 3
   }

   It 'keeps the volume indicator distinct against the deck' {
      $brushes.HighContrast.SliderThumbBackground | Should -BeExactly '{ThemeResource SystemColorButtonTextColor}'
      $brushes.HighContrast.SliderTrackValueFill | Should -BeExactly '{ThemeResource SystemColorHighlightColor}'
      foreach($key in 'SliderThumbBackground', 'SliderTrackValueFill')
      {
         Measure-Contrast $brushes.Default[$key] $brushes.Default.PlayerSurface | Should -BeGreaterOrEqual 3 -Because $key
         Measure-Contrast $brushes.Light[$key] $brushes.Light.PlayerSurface | Should -BeGreaterOrEqual 3 -Because $key
      }
   }

   It 'uses the tested primary color pair for selected Activity log controls in every theme' {
      [xml]$application = Get-Content -LiteralPath "$PSScriptRoot/../src/Unda22/App.xaml" -Raw
      $application.SelectNodes("//*[@Source='ms-appx:///PlayerTheme.xaml']").Count | Should -Be 1
      foreach($theme in 'Default', 'Light', 'HighContrast')
      {
         $dictionary = $player.SelectSingleNode("//*[local-name()='ResourceDictionary' and @*[local-name()='Key']='$theme' and *[@*[local-name()='Key']='PlayFill']]")
         $dictionary.SelectSingleNode("*[@*[local-name()='Key']='ToggleButtonBackgroundChecked']").ResourceKey | Should -BeExactly 'PlayFill'
         $dictionary.SelectSingleNode("*[@*[local-name()='Key']='ToggleButtonForegroundChecked']").ResourceKey | Should -BeExactly 'PlayText'
      }
   }
}
