using System.Windows.Markup;

// XAML에서 네임스페이스 하나로 모두 쓴다: xmlns:yh="https://github.com/ironhiro/YhLibrary/wpf"
[assembly: XmlnsDefinition("https://github.com/ironhiro/YhLibrary/wpf", "YhLibrary.Wpf.Converters")]
[assembly: XmlnsDefinition("https://github.com/ironhiro/YhLibrary/wpf", "YhLibrary.Wpf.Animation")]
[assembly: XmlnsDefinition("https://github.com/ironhiro/YhLibrary/wpf", "YhLibrary.Wpf.Controls")]
[assembly: XmlnsDefinition("https://github.com/ironhiro/YhLibrary/wpf", "YhLibrary.Wpf.Behaviors")]
[assembly: XmlnsDefinition("https://github.com/ironhiro/YhLibrary/wpf", "YhLibrary.Wpf.Input")]
[assembly: XmlnsDefinition("https://github.com/ironhiro/YhLibrary/wpf", "YhLibrary.Wpf.Theming")]
[assembly: XmlnsPrefix("https://github.com/ironhiro/YhLibrary/wpf", "yh")]
