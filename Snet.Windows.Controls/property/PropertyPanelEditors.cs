using Snet.Windows.Controls.property.wpf;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Snet.Windows.Controls.property;

/// <summary>为单个属性面板指定字段编辑器。字段名只在当前对象层级内匹配。</summary>
public sealed class PropertyPanelEditors : PropertyGridControlFactory
{
    /// <summary>当前对象层级的字段名与编辑器创建函数映射；同名的子对象字段使用独立配置。</summary>
    private readonly Dictionary<string, Func<PropertyItem, FrameworkElement>> editors = new();

    /// <summary>文本修改时立即更新数据源。嵌套面板默认沿用此设置。</summary>
    public bool AutoUpdateText { get; set; }

    /// <summary>在当前行展开对象的属性，并单独配置子对象的字段。</summary>
    /// <param name="name">当前对象上持有子对象的属性名。</param>
    /// <param name="configure">创建子面板时用来配置其字段的回调。</param>
    public void Nested(string name, Action<PropertyPanelEditors> configure)
    {
        editors[name] = property =>
        {
            // 对象名称由分组标题显示，属性行占满两列。
            property.HeaderPlacement = core.DataAnnotations.HeaderPlacement.Collapsed;
            var nested = new PropertyControl();
            nested.SetBinding(PropertyControl.SectionTitleProperty, new Binding(nameof(PropertyItem.DisplayName)) { Source = property, Mode = BindingMode.OneWay });
            nested.ConfigureEditors(child =>
            {
                child.AutoUpdateText = AutoUpdateText;
                configure(child);
            });
            nested.SetBinding(PropertyControl.BasicsDataProperty, property.CreateOneWayBinding());
            return nested;
        };
    }

    /// <summary>使用资源中的 DataTemplate 展示属性值，模板的数据上下文是属性值。</summary>
    /// <param name="name">待展示的属性名。</param>
    /// <param name="resourceKey">包含该属性展示模板的 WPF 资源键。</param>
    public void Template(string name, object resourceKey)
    {
        editors[name] = property =>
        {
            var host = new ContentControl();
            host.SetResourceReference(ContentControl.ContentTemplateProperty, resourceKey);
            host.SetBinding(ContentControl.ContentProperty, property.CreateOneWayBinding());
            return host;
        };
    }

    /// <summary>使用与普通文本框相同的主题样式，遮蔽字符串属性的输入。</summary>
    /// <param name="name">以遮蔽文本显示并编辑的字符串属性名。</param>
    public void Password(string name) => editors[name] = CreatePasswordControl;

    /// <summary>按行编辑 List&lt;string&gt; 或字符串数组。保存时去除首尾空白与空行。</summary>
    /// <param name="name">绑定到多行输入框的字符串集合属性名。</param>
    /// <param name="height">输入框高度，单位为 WPF 设备无关像素。</param>
    public void StringLines(string name, double height)
    {
        editors[name] = property => CreateLines(property, height, property.IsReadOnly, new LinesConverter<string>(line => line));
    }

    /// <summary>将集合的每个元素格式化为一行只读文本。</summary>
    /// <typeparam name="T">集合中单个元素的类型。</typeparam>
    /// <param name="name">要展示的集合属性名。</param>
    /// <param name="height">显示区域高度，单位为 WPF 设备无关像素。</param>
    /// <param name="format">将一个元素转换为一行显示文本的函数。</param>
    public void ReadOnlyLines<T>(string name, double height, Func<T, string> format)
    {
        editors[name] = property => CreateLines(property, height, true, new LinesConverter<T>(format));
    }

    /// <summary>优先使用当前层级为字段注册的编辑器，其余字段交由基础工厂创建；启用即时更新时同步设置属性项。</summary>
    public override FrameworkElement CreateControl(PropertyItem property, PropertyControlFactoryOptions options)
    {
        if (AutoUpdateText) property.AutoUpdateText = true;
        return editors.TryGetValue(property.PropertyName, out var create)
            ? create(property) : base.CreateControl(property, options);
    }

    /// <summary>保留基础工厂对只读布尔值的呈现，仅对返回的复选框应用主题样式。</summary>
    protected override FrameworkElement CreateBoolControl(PropertyItem property)
    {
        var editor = base.CreateBoolControl(property);
        if (editor is CheckBox) editor.SetResourceReference(FrameworkElement.StyleProperty, "MaterialDesignSecondaryCheckBox");
        return editor;
    }

    /// <summary>创建禁用明文显示的密码框，沿用普通输入框的边框模板，并在密码变化时更新绑定。</summary>
    protected override FrameworkElement CreatePasswordControl(PropertyItem property)
    {
        var editor = new Wpf.Ui.Controls.PasswordBox
        {
            Height = 30,
            Padding = new Thickness(6, 0, 0, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            IsReadOnly = property.IsReadOnly,
            RevealButtonEnabled = false
        };
        editor.SetResourceReference(FrameworkElement.StyleProperty, "DefaultTextBoxStyle");
        editor.SetBinding(Wpf.Ui.Controls.PasswordBox.PasswordProperty, property.CreateBinding(UpdateSourceTrigger.PropertyChanged));
        return editor;
    }

    /// <summary>创建指定高度的多行编辑器，通过转换器在集合与文本之间映射；只读行使用单向绑定。</summary>
    /// <param name="property">提供属性名、数据源和绑定配置的属性项。</param>
    /// <param name="height">编辑器高度，单位为 WPF 设备无关像素。</param>
    /// <param name="readOnly">是否禁止编辑和回写。</param>
    /// <param name="converter">负责逐行格式化和可编辑集合回写的转换器。</param>
    /// <returns>已绑定到目标集合属性的文本编辑器。</returns>
    private static FrameworkElement CreateLines(PropertyItem property, double height, bool readOnly, IValueConverter converter)
    {
        var editor = new TextBoxEx
        {
            AcceptsReturn = true,
            IsReadOnly = readOnly,
            Height = height,
            VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var binding = property.CreateBinding(UpdateSourceTrigger.PropertyChanged);
        if (readOnly) binding.Mode = BindingMode.OneWay;
        binding.Converter = converter;
        editor.SetBinding(TextBox.TextProperty, binding);
        return editor;
    }

    /// <summary>在集合与逐行文本之间转换，元素的显示格式由调用方提供。</summary>
    /// <typeparam name="T">显示时读取的集合元素类型。</typeparam>
    /// <param name="format">将一个元素格式化为一行文本。</param>
    private sealed class LinesConverter<T>(Func<T, string> format) : IValueConverter
    {
        /// <summary>按源集合的顺序逐项格式化，再用系统换行符连接；源值为空或类型不匹配时显示空串。</summary>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is IEnumerable<T> items ? string.Join(Environment.NewLine, items.Select(format)) : string.Empty;

        /// <summary>拆分编辑器文本并去除空行和行首尾空白；按目标类型返回字符串数组或列表。</summary>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var lines = ((string)value).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return targetType == typeof(string[]) ? lines : lines.ToList();
        }
    }
}
