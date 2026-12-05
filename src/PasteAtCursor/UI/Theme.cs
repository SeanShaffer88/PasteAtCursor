using Microsoft.Win32;

namespace PasteAtCursor.UI;

/// <summary>Light or dark menus: "system" follows the Windows app mode.</summary>
internal static class Theme
{
    public static bool IsDark(string setting) => setting switch
    {
        "dark" => true,
        "light" => false,
        _ => SystemUsesDark()
    };

    static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void Apply(ToolStrip menu, bool dark)
    {
        menu.RenderMode = ToolStripRenderMode.Professional;
        menu.Renderer = dark ? new DarkRenderer() : new LightRenderer();
        menu.BackColor = dark ? DarkColors.Back : SystemColors.Menu;
        menu.ForeColor = dark ? DarkColors.Text : SystemColors.MenuText;
        foreach (ToolStripItem item in menu.Items)
        {
            ApplyItem(item, dark);
        }
    }

    static void ApplyItem(ToolStripItem item, bool dark)
    {
        item.ForeColor = dark ? DarkColors.Text : SystemColors.MenuText;
        if (item is ToolStripMenuItem mi && mi.HasDropDownItems)
        {
            Apply(mi.DropDown, dark);
        }
    }

    sealed class LightRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? SystemColors.MenuText : SystemColors.GrayText;
            base.OnRenderItemText(e);
        }
    }

    sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) => RoundedEdges = false;

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Highlighted items keep light text on a dark highlight (never white on white).
            e.TextColor = e.Item.Enabled ? DarkColors.Text : DarkColors.Disabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = DarkColors.Text;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            using var bg = new SolidBrush(DarkColors.Selected);
            e.Graphics.FillRectangle(bg, r);
            using var pen = new Pen(DarkColors.Text, 2);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, new[]
            {
                new PointF(r.Left + r.Width * 0.25f, r.Top + r.Height * 0.5f),
                new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.68f),
                new PointF(r.Left + r.Width * 0.75f, r.Top + r.Height * 0.32f)
            });
        }
    }

    sealed class DarkColors : ProfessionalColorTable
    {
        public static readonly Color Back = Color.FromArgb(43, 43, 43);
        public static readonly Color Selected = Color.FromArgb(65, 65, 65);
        public static readonly Color Border = Color.FromArgb(70, 70, 70);
        public static readonly Color Text = Color.FromArgb(240, 240, 240);
        public static readonly Color Disabled = Color.FromArgb(150, 150, 150);

        public override Color ToolStripDropDownBackground => Back;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Selected;
        public override Color MenuItemSelected => Selected;
        public override Color MenuItemSelectedGradientBegin => Selected;
        public override Color MenuItemSelectedGradientEnd => Selected;
        public override Color MenuItemPressedGradientBegin => Selected;
        public override Color MenuItemPressedGradientEnd => Selected;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Selected;
        public override Color CheckSelectedBackground => Selected;
        public override Color CheckPressedBackground => Selected;
    }
}
