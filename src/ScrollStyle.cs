using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace RouteCanvas
{
    internal sealed partial class Desktop
    {
        private void SetScrollStyle()
        {
            var style=(Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
               xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
              <Setter Property='Width' Value='11'/>
              <Setter Property='Height' Value='Auto'/>
              <Setter Property='MinHeight' Value='14'/>
              <Setter Property='Background' Value='#111C28'/>
              <Setter Property='Template'>
               <Setter.Value><ControlTemplate TargetType='ScrollBar'>
                <Grid Background='{TemplateBinding Background}'>
                 <Grid.Resources>
                  <Style x:Key='empty' TargetType='RepeatButton'>
                    <Setter Property='Focusable' Value='False'/>
                    <Setter Property='Template'><Setter.Value>
                     <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </Setter.Value></Setter>
                  </Style>
                 </Grid.Resources>
                 <Track x:Name='PART_Track' IsDirectionReversed='True'>
                   <Track.DecreaseRepeatButton>
                    <RepeatButton x:Name='less' Command='ScrollBar.PageUpCommand' Style='{StaticResource empty}'/>
                   </Track.DecreaseRepeatButton>
                   <Track.IncreaseRepeatButton>
                    <RepeatButton x:Name='more' Command='ScrollBar.PageDownCommand' Style='{StaticResource empty}'/>
                   </Track.IncreaseRepeatButton>
                   <Track.Thumb>
                     <Thumb>
                      <Thumb.Template><ControlTemplate TargetType='Thumb'>
                        <Border Background='Transparent'>
                         <Border x:Name='handle' Margin='2' CornerRadius='3' Background='#405368'/>
                        </Border>
                        <ControlTemplate.Triggers>
                         <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='handle' Property='Background' Value='#7497A7'/></Trigger>
                         <Trigger Property='IsDragging' Value='True'><Setter TargetName='handle' Property='Background' Value='#63E6E0'/></Trigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate></Thumb.Template>
                     </Thumb>
                   </Track.Thumb>
                 </Track>
                </Grid>
                <ControlTemplate.Triggers>
                  <Trigger Property='Orientation' Value='Horizontal'>
                    <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
                    <Setter TargetName='less' Property='Command' Value='ScrollBar.PageLeftCommand'/>
                    <Setter TargetName='more' Property='Command' Value='ScrollBar.PageRightCommand'/>
                  </Trigger>
                </ControlTemplate.Triggers>
               </ControlTemplate></Setter.Value>
              </Setter>
              <Style.Triggers>
                <Trigger Property='Orientation' Value='Horizontal'>
                  <Setter Property='Width' Value='Auto'/>
                  <Setter Property='Height' Value='11'/>
                  <Setter Property='MinHeight' Value='0'/>
                  <Setter Property='MinWidth' Value='14'/>
                </Trigger>
              </Style.Triggers>
            </Style>");
            Resources[typeof(ScrollBar)]=style;
        }
    }
}
