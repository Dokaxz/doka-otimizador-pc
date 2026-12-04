// Janela e blocos de montagem: secao (titulo + bloco), linha (titulo, descricao, valor, controle), toggle, botao, dialogo.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

public class Row
{
    public Border Root; public TextBlock Title, Desc, Value; public ContentControl Slot;
    public CheckBox Check; public object Tag;
}

public static class Ui
{
    public static Window W;
    static string styles;
    public static string Res(string name)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
    }
    public static object Parse(string name)
    {
        if (styles == null) styles = Res("Styles.xaml");
        return XamlReader.Parse(Res(name).Replace("%%STYLES%%", styles));
    }
    public static T Find<T>(string name) where T : class { return W.FindName(name) as T; }

    // Traduz os textos fixos que vieram do XAML (o codigo ja passa os seus por Doka.T).
    public static void Translate(DependencyObject root)
    {
        if (!Doka.En || root == null) return;
        var tb = root as TextBlock;
        if (tb != null && !string.IsNullOrEmpty(tb.Text) && tb.Inlines.Count <= 1) tb.Text = Doka.T(tb.Text);
        var cc = root as ContentControl;
        if (cc != null && cc.Content is string) cc.Content = Doka.T((string)cc.Content);
        var fe = root as FrameworkElement;
        if (fe != null && fe.ToolTip is string) fe.ToolTip = Doka.T((string)fe.ToolTip);
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject) Translate((DependencyObject)child);
    }

    public static StackPanel Section(Panel parent, string caption)
    {
        var cap = new TextBlock { Text = Doka.T(caption), Style = (Style)W.FindResource("Cap") };
        cap.Margin = parent.Children.Count > 0 ? new Thickness(2, 28, 0, 10) : new Thickness(2, 0, 0, 10);      // mais espaco acima do que abaixo
        var group = new Border { Style = (Style)W.FindResource("Group") };
        var panel = new StackPanel(); group.Child = panel;
        parent.Children.Add(cap); parent.Children.Add(group);
        return panel;
    }
    // Bloco extra logo abaixo de uma secao.
    public static StackPanel SubGroup(Panel parent)
    {
        var panel = new StackPanel();
        parent.Children.Add(new Border { Style = (Style)W.FindResource("Group"), Margin = new Thickness(0, 10, 0, 0), Child = panel });
        return panel;
    }
    public static Row AddRow(Panel panel, string title, string desc)
    {
        var b = (Border)Parse("Row.xaml");
        if (panel.Children.Count > 0) b.BorderThickness = new Thickness(0, 1, 0, 0);
        var r = new Row { Root = b, Title = (TextBlock)b.FindName("t"), Desc = (TextBlock)b.FindName("d"), Value = (TextBlock)b.FindName("v"), Slot = (ContentControl)b.FindName("slot") };
        r.Title.Text = Doka.T(title); r.Desc.Text = Doka.T(desc);
        if (string.IsNullOrEmpty(desc)) r.Desc.Visibility = Visibility.Collapsed;
        panel.Children.Add(b);
        return r;
    }
    public static CheckBox Switch(bool on) { return new CheckBox { Style = (Style)W.FindResource("Switch"), IsChecked = on }; }
    public static Button Btn(string text, string style = "Ghost")
    {
        return new Button { Content = Doka.T(text), Style = (Style)W.FindResource(style), Height = 32 };
    }
    public static Row ButtonRow(Panel panel, string title, string desc, string button, Action<Button> click, string style = "Ghost", object tag = null)
    {
        var r = AddRow(panel, title, desc);
        var b = Btn(button, style); b.Tag = tag; b.Click += (s, e) => click(b);
        r.Slot.Content = b; r.Tag = tag;
        return r;
    }
    public static StackPanel Buttons(params Button[] bs)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in bs) { if (sp.Children.Count > 0) b.Margin = new Thickness(8, 0, 0, 0); sp.Children.Add(b); }
        return sp;
    }
    public static Button Btn(string text, Action click, string style = "Ghost") { var b = Btn(text, style); b.Click += (s, e) => click(); return b; }

    // ── movimento ──
    // Curto (120-200 ms), ease-out forte, so para mostrar estado. Com as animacoes do Windows desligadas,
    // os fades continuam (leves, ajudam a entender a troca) e so o que muda de tamanho fica parado.
    public static readonly bool Motion = SystemParameters.ClientAreaAnimation;
    static readonly KeySpline EaseOut = new KeySpline(0.23, 1, 0.32, 1);
    public static AnimationTimeline Anim(double from, double to, int ms)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), EaseOut));
        return a;
    }
    public static void FadeIn(UIElement el, int ms = 140) { el.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, ms)); }

    // Dialogo escuro de confirmacao. Esc fecha; Enter confirma.
    public static bool Ask(string title, string msg, string yes = "Continuar", string no = "Cancelar")
    {
        var d = (Window)Parse("Dialog.xaml");
        if (W.IsVisible) d.Owner = W; else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ((TextBlock)d.FindName("T")).Text = Doka.T(title); ((TextBlock)d.FindName("M")).Text = Doka.T(msg);
        var by = (Button)d.FindName("Yes"); var bn = (Button)d.FindName("No");
        by.Content = Doka.T(yes); bn.Content = Doka.T(no);
        bool answer = false;
        by.IsDefault = true;
        by.Click += (s, e) => { answer = true; d.Close(); };
        bn.Click += (s, e) => d.Close();
        d.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) d.Close(); };
        d.Loaded += (s, e) =>
        {
            var card = (Border)d.FindName("Card");
            card.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 180));
            if (Motion)
            {
                ((ScaleTransform)card.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, Anim(0.96, 1, 180));
                ((ScaleTransform)card.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, Anim(0.96, 1, 180));
            }
            by.Focus();
        };
        d.ShowDialog();
        return answer;
    }
}
