using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BlatmetroBrowser;

public partial class ErrorView : UserControl
{
    private PageError? _rendered;

    public ErrorView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Art.Height = Math.Clamp(ActualHeight * .275, 94, 176);
    }

    internal void ApplyTheme(bool dark)
    {
        static Color C(string value) => (Color)ColorConverter.ConvertFromString(value);
        void Set(string key, string light, string night) =>
            Resources["Error" + key] = new SolidColorBrush(C(dark ? night : light));
        Set("Background", "#F9F9FF", "#090D19");
        Set("Panel", "#F4F5FC", "#121928");
        Set("Text", "#0A0D18", "#FAFBFF");
        Set("Border", "#E0E1EF", "#273041");
        Set("Outline", "#ADBFEF", "#4257A2");
        Set("Link", "#095BDD", "#95D5FF");
        Resources["ErrorCorner"] = new LinearGradientBrush(C(dark ? "#40208180" : "#40365DFF"), Colors.Transparent, 65);
        Resources["ErrorCloud"] = new LinearGradientBrush(C(dark ? "#303779" : "#DADDFB"), Colors.Transparent, 90);
        Resources["Symbol"] = new LinearGradientBrush(C(dark ? "#54B6FF" : "#A8C5FF"), C(dark ? "#7569FC" : "#6A7EE9"), 36);
        if (_rendered != null) Draw(_rendered.Code);
    }

    internal void ShowError(PageError error, string address, string diagnostic)
    {
        if (_rendered != error)
        {
            Draw(error.Code);
            Details.IsChecked = true;
            _rendered = error;
        }
        Heading.Text = error.Title;
        Description.Text = error.Description;
        Code.Text = error.Code;
        var site = new Uri(address).IdnHost;
        DetailText.Text = $"{site} · {diagnostic}";
    }

    private void Draw(string code)
    {
        Illustration.Children.Clear();
        var ink = (Brush)Resources["Symbol"];
        var red = (Brush)Resources["Danger"];
        var paper = (Brush)Resources["ErrorBackground"];
        void Put(UIElement element, double x = 0, double y = 0)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            Illustration.Children.Add(element);
        }
        void Shape(string data, double stroke = 0, Brush? fill = null, Brush? line = null) =>
            Put(new Path { Data = Geometry.Parse(data), Fill = fill, Stroke = line ?? ink,
                StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round });
        void Dot(double x, double y, double r, Brush color) =>
            Put(new Ellipse { Width = 2*r, Height = 2*r, Fill = color }, x-r, y-r);
        void Rect(double x, double y, double w, double h, double radius, Brush color) =>
            Put(new Rectangle { Width = w, Height = h, RadiusX = radius, RadiusY = radius, Fill = color }, x, y);
        void Label(string text, double x, double y, double width, double size, Brush color) =>
            Put(new TextBlock { Width = width, Text = text, FontWeight = FontWeights.Bold, FontSize = size,
                TextAlignment = TextAlignment.Center, Foreground = color }, x, y);
        void Badge(string text)
        {
            Rect(110, 91, 89, 52, 14, red);
            Label(text, 110, 94, 89, 32, Brushes.White);
        }
        void Cross()
        {
            Dot(155, 113, 33, red);
            Shape("M143,101 L167,125 M167,101 L143,125", 8, null, Brushes.White);
        }
        switch (code)
        {
            case "ERR_INTERNET_DISCONNECTED":
                Shape("M12,49 Q96,-21 180,49 M40,80 Q96,33 152,80 M69,108 Q96,84 123,108", 21);
                Dot(96, 135, 12, ink);
                Cross();
                break;
            case "ERR_TIMED_OUT":
                Shape("M84,11 H116 M100,13 V31 M43,35 L54,47 M157,35 L146,47 M100,30 A55,55 0 1 0 101,30Z", 11);
                Shape("M100,62 V85 L119,100 M100,39 V44 M100,126 V131 M54,85 H59 M141,85 H146", 6);
                Dot(100,85,9,ink);
                Dot(155,115,31,red);
                Label("!",124,81,62,46,Brushes.White);
                break;
            case "ERR_NAME_NOT_RESOLVED":
                Shape("M98,9 A65,65 0 1 0 99,9Z M33,74 H163 M48,33 Q98,55 148,33 M48,115 Q98,93 148,115 M98,9 C51,21 51,127 98,139 C145,127 145,21 98,9", 10);
                Badge("DNS");
                break;
            case "HTTP 403":
                Shape("M70,7 H130 L173,47 V104 L130,144 H70 L27,104 V47Z", 0, red);
                Shape("M68,83 V48 Q72,39 77,48 V72 H81 V35 Q86,26 91,35 V70 H95 V30 Q100,19 105,30 V70 H109 V37 Q114,27 119,37 V84 L130,70 Q146,59 138,80 L116,118 H86 Q68,104 68,83Z", 0, Brushes.White);
                break;
            case "HTTP 404":
                Shape("M45,138 V13 H134 L177,52 V138 Z M134,17 V52 H171", 10, paper);
                Label("404",42,46,135,51,(Brush)Resources["Action"]);
                break;
            case "HTTP 502":
                Shape("M62,117 H51 C-3,117 0,52 48,52 C58,-1 136,-5 151,53 C207,57 192,117 159,117Z",11,paper);
                Shape("M78,58 V94 M65,81 L78,94 91,81 M118,94 V58 M105,70 L118,57 131,70",9);
                Badge("502");
                break;
            case "HTTP 500":
            case "HTTP 503":
            case "ERR_CONNECTION_REFUSED":
                for (int i = 0; i < 3; i++)
                {
                    var y = 12 + i * 43;
                    Rect(23,y,148,38,12,ink);
                    Dot(44,y+19,6,paper);
                    Dot(62,y+19,6,paper);
                    Dot(149,y+19,6,paper);
                }
                if (code.StartsWith("HTTP")) Badge(code[5..]);
                else Cross();
                break;
            default:
                if (code.StartsWith("ERR_CERT"))
                {
                    Shape("M100,8 Q131,27 165,31 V76 Q164,119 100,143 Q35,119 35,76 V31 Q69,27 100,8Z",11,paper);
                    Shape("M84,71 V57 A16,16 0 0 1 116,57 V71",8);
                    Rect(74,65,52,39,7,ink);
                    Dot(100,80,6,paper);
                    Rect(97,80,6,14,3,paper);
                    Cross();
                }
                else
                {
                    Shape("M59,68 V49 A39,39 0 0 1 137,49 V68 M44,68 H152 V135 H44Z",12,paper);
                    Dot(98,96,11,ink);
                    Rect(93,95,10,24,4,ink);
                    Shape("M160,67 L200,142 H120Z",0,red);
                    Label("!",124,78,72,44,Brushes.White);
                }
                break;
        }
    }
}
