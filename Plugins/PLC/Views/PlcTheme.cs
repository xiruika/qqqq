using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Plugins.PLC;

internal static class PlcTheme
{
    public static readonly SolidColorBrush CanvasBrush = Brush(0xE9, 0xED, 0xF1);
    public static readonly SolidColorBrush PanelBrush = Brush(0xFF, 0xFF, 0xFF);
    public static readonly SolidColorBrush PanelSubtleBrush = Brush(0xF3, 0xF6, 0xF8);
    public static readonly SolidColorBrush PanelHeadBrush = Brush(0xF6, 0xF8, 0xFA);
    public static readonly SolidColorBrush RowHoverBrush = Brush(0xF1, 0xF5, 0xF8);
    public static readonly SolidColorBrush LineBrush = Brush(0xD4, 0xDC, 0xE3);
    public static readonly SolidColorBrush LineSoftBrush = Brush(0xE5, 0xEA, 0xEF);
    public static readonly SolidColorBrush LineStrongBrush = Brush(0xB6, 0xC1, 0xCB);
    public static readonly SolidColorBrush InkBrush = Brush(0x18, 0x21, 0x2A);
    public static readonly SolidColorBrush Ink2Brush = Brush(0x3D, 0x4A, 0x56);
    public static readonly SolidColorBrush Ink3Brush = Brush(0x58, 0x66, 0x74);
    public static readonly SolidColorBrush AccentBrush = Brush(0x2C, 0x5F, 0x80);
    public static readonly SolidColorBrush AccentStrongBrush = Brush(0x22, 0x4C, 0x67);
    public static readonly SolidColorBrush AccentSoftBrush = Brush(0xE6, 0xEF, 0xF6);
    public static readonly SolidColorBrush AccentLineBrush = Brush(0x9D, 0xB9, 0xCE);
    public static readonly SolidColorBrush DangerBrush = Brush(0xB9, 0x1C, 0x1C);

    public static readonly FontFamily UiFont = new("Microsoft YaHei UI");
    public static readonly FontFamily NumberFont = new("Bahnschrift, Segoe UI, Microsoft YaHei UI");

    public static readonly ResourceDictionary Resources = BuildResources();

    public static Style ButtonStyle => (Style)Resources["PlcButton"];
    public static Style PrimaryButtonStyle => (Style)Resources["PlcPrimaryButton"];
    public static Style TextBoxStyle => (Style)Resources["PlcTextBox"];
    public static Style ComboBoxStyle => (Style)Resources["PlcComboBox"];
    public static Style CheckBoxStyle => (Style)Resources["PlcCheckBox"];
    public static Style TabControlStyle => (Style)Resources["PlcTabControl"];
    public static Style TabItemStyle => (Style)Resources["PlcTabItem"];
    public static Style ListBoxItemStyle => (Style)Resources["PlcListBoxItem"];

    public static Border PanelCard() => new()
    {
        Background = PanelBrush,
        BorderBrush = LineBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Effect = new DropShadowEffect
        {
            BlurRadius = 6,
            ShadowDepth = 1,
            Direction = 270,
            Opacity = 0.08,
            Color = Color.FromRgb(0x18, 0x21, 0x2A)
        }
    };

    private static SolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

    private static ResourceDictionary BuildResources() => (ResourceDictionary)XamlReader.Parse("""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

  <Style x:Key="PlcButtonBase" TargetType="Button">
    <Setter Property="Height" Value="30"/>
    <Setter Property="Padding" Value="12,0"/>
    <Setter Property="Margin" Value="0"/>
    <Setter Property="Background" Value="#FFFFFF"/>
    <Setter Property="BorderBrush" Value="#B6C1CB"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Foreground" Value="#18212A"/>
    <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="FontWeight" Value="SemiBold"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd"
                  Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="4"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="#2C5F80"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="PlcButton" TargetType="Button" BasedOn="{StaticResource PlcButtonBase}">
    <Style.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
        <Setter Property="Background" Value="#F1F5F8"/>
        <Setter Property="BorderBrush" Value="#8FA0AF"/>
      </Trigger>
      <Trigger Property="IsPressed" Value="True">
        <Setter Property="Background" Value="#E6ECF0"/>
      </Trigger>
      <Trigger Property="IsEnabled" Value="False">
        <Setter Property="Opacity" Value="0.45"/>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style x:Key="PlcPrimaryButton" TargetType="Button" BasedOn="{StaticResource PlcButtonBase}">
    <Setter Property="Background" Value="#2C5F80"/>
    <Setter Property="BorderBrush" Value="#2C5F80"/>
    <Setter Property="Foreground" Value="#FFFFFF"/>
    <Style.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
        <Setter Property="Background" Value="#224C67"/>
        <Setter Property="BorderBrush" Value="#224C67"/>
      </Trigger>
      <Trigger Property="IsPressed" Value="True">
        <Setter Property="Background" Value="#1B3E55"/>
        <Setter Property="BorderBrush" Value="#1B3E55"/>
      </Trigger>
      <Trigger Property="IsEnabled" Value="False">
        <Setter Property="Opacity" Value="0.45"/>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType="Button" BasedOn="{StaticResource PlcButton}"/>

  <Style x:Key="PlcTextBox" TargetType="TextBox">
    <Setter Property="MinHeight" Value="28"/>
    <Setter Property="Padding" Value="7,3"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Background" Value="#FFFFFF"/>
    <Setter Property="Foreground" Value="#18212A"/>
    <Setter Property="BorderBrush" Value="#B6C1CB"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="FontFamily" Value="Bahnschrift, Segoe UI, Microsoft YaHei UI"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="CaretBrush" Value="#2C5F80"/>
    <Setter Property="SelectionBrush" Value="#9DB9CE"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TextBox">
          <Border x:Name="Bd"
                  Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="4"
                  SnapsToDevicePixels="True">
            <ScrollViewer x:Name="PART_ContentHost"
                          Margin="{TemplateBinding Padding}"
                          VerticalAlignment="Center"
                          Focusable="False"
                          HorizontalScrollBarVisibility="Hidden"
                          VerticalScrollBarVisibility="Hidden"/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property="IsEnabled" Value="False">
        <Setter Property="Opacity" Value="0.55"/>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType="TextBox" BasedOn="{StaticResource PlcTextBox}"/>

  <Style x:Key="PlcComboBox" TargetType="ComboBox">
    <Setter Property="MinHeight" Value="28"/>
    <Setter Property="Background" Value="#FFFFFF"/>
    <Setter Property="Foreground" Value="#18212A"/>
    <Setter Property="BorderBrush" Value="#B6C1CB"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="FontFamily" Value="Bahnschrift, Segoe UI, Microsoft YaHei UI"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid SnapsToDevicePixels="True">
            <ToggleButton x:Name="ToggleButton" Focusable="False" ClickMode="Press"
                          IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="Bd" Background="#FFFFFF" BorderBrush="#B6C1CB" BorderThickness="1" CornerRadius="4">
                    <Path Data="M0,0 L4,4 L8,0" Stroke="#495563" StrokeThickness="1.5"
                          HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,10,0" IsHitTestVisible="False"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Bd" Property="BorderBrush" Value="#8FA0AF"/>
                    </Trigger>
                    <Trigger Property="IsChecked" Value="True">
                      <Setter TargetName="Bd" Property="BorderBrush" Value="#2C5F80"/>
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                      <Setter Property="Opacity" Value="0.55"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible="False"
                              Content="{TemplateBinding SelectionBoxItem}"
                              ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                              ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"
                              ContentStringFormat="{TemplateBinding SelectionBoxItemStringFormat}"
                              Margin="9,0,26,0"
                              VerticalAlignment="Center"
                              HorizontalAlignment="Left"/>
            <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}"
                   AllowsTransparency="True" Focusable="False" PopupAnimation="None">
              <Border x:Name="DropDownBorder"
                      MinWidth="{TemplateBinding ActualWidth}"
                      MaxHeight="260"
                      Margin="0,2,0,0"
                      Padding="2"
                      Background="#FFFFFF"
                      BorderBrush="#B6C1CB"
                      BorderThickness="1"
                      CornerRadius="4">
                <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.55"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Setter Property="ItemContainerStyle">
      <Setter.Value>
        <Style TargetType="ComboBoxItem">
          <Setter Property="Padding" Value="8,5"/>
          <Setter Property="Foreground" Value="#18212A"/>
          <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
          <Setter Property="FontSize" Value="13"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="ComboBoxItem">
                <Border x:Name="Bd" Background="Transparent" Padding="{TemplateBinding Padding}" CornerRadius="3">
                  <ContentPresenter/>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsHighlighted" Value="True">
                    <Setter TargetName="Bd" Property="Background" Value="#E6EFF6"/>
                  </Trigger>
                  <Trigger Property="IsSelected" Value="True">
                    <Setter TargetName="Bd" Property="Background" Value="#E6EFF6"/>
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBox" BasedOn="{StaticResource PlcComboBox}"/>

  <Style x:Key="PlcCheckBox" TargetType="CheckBox">
    <Setter Property="Foreground" Value="#3D4A56"/>
    <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <StackPanel Orientation="Horizontal" VerticalAlignment="Center" HorizontalAlignment="Left" Background="Transparent">
            <Grid Width="36" Height="20" VerticalAlignment="Center">
              <Border x:Name="Track" CornerRadius="10" Background="#C3CCD5"/>
              <Ellipse x:Name="Thumb" Width="16" Height="16" Fill="#FFFFFF" HorizontalAlignment="Left" Margin="2,0,0,0">
                <Ellipse.Effect>
                  <DropShadowEffect BlurRadius="2" ShadowDepth="1" Opacity="0.28" Color="#18212A"/>
                </Ellipse.Effect>
              </Ellipse>
            </Grid>
            <ContentPresenter Margin="8,0,0,0" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Track" Property="Background" Value="#2C5F80"/>
              <Setter TargetName="Thumb" Property="HorizontalAlignment" Value="Right"/>
              <Setter TargetName="Thumb" Property="Margin" Value="0,0,2,0"/>
            </Trigger>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Track" Property="Opacity" Value="0.88"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="CheckBox" BasedOn="{StaticResource PlcCheckBox}"/>

  <Style x:Key="PlcListBoxItem" TargetType="ListBoxItem">
    <Setter Property="Foreground" Value="#18212A"/>
    <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="Padding" Value="10,0,10,0"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ListBoxItem">
          <Grid SnapsToDevicePixels="True" MinHeight="32" Background="Transparent">
            <Border x:Name="Bg" Background="Transparent" BorderBrush="#2C5F80" BorderThickness="3,0,0,0"/>
            <Border x:Name="Line" Height="1" VerticalAlignment="Bottom" Background="#E5EAEF"/>
            <ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="Center"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bg" Property="Background" Value="#F1F5F8"/>
            </Trigger>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="Bg" Property="Background" Value="#E6EFF6"/>
              <Setter Property="FontWeight" Value="SemiBold"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ListBoxItem" BasedOn="{StaticResource PlcListBoxItem}"/>

  <Style x:Key="PlcTabControl" TargetType="TabControl">
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="BorderThickness" Value="0"/>
    <Setter Property="Padding" Value="0"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TabControl">
          <Grid>
            <Grid.RowDefinitions>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="*"/>
            </Grid.RowDefinitions>
            <Border Grid.Row="0" Background="#FFFFFF" BorderBrush="#D4DCE3" BorderThickness="0,0,0,1" CornerRadius="6,6,0,0" Padding="8,0,0,0">
              <TabPanel IsItemsHost="True"/>
            </Border>
            <ContentPresenter x:Name="PART_SelectedContentHost" Grid.Row="1" ContentSource="SelectedContent"/>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="PlcTabItem" TargetType="TabItem">
    <Setter Property="Foreground" Value="#586674"/>
    <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="FontWeight" Value="Medium"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TabItem">
          <Border x:Name="Bd" Background="Transparent" BorderBrush="Transparent" BorderThickness="0,0,0,2" Padding="14,8,14,7">
            <ContentPresenter ContentSource="Header" HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter Property="Foreground" Value="#18212A"/>
            </Trigger>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="#2C5F80"/>
              <Setter Property="Foreground" Value="#18212A"/>
              <Setter Property="FontWeight" Value="SemiBold"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

</ResourceDictionary>
""");
}
