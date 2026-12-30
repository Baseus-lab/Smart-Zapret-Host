using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartZapretHost
{
    class DarkTrayRenderer : ToolStripProfessionalRenderer
    {
        private static Color ToDrawing(System.Windows.Media.SolidColorBrush brush)
        {
            var c = brush.Color;
            return Color.FromArgb(c.R, c.G, c.B);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(ToDrawing(UiTheme.BgSurface)))
                e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(ToDrawing(UiTheme.BgSurfaceHover)))
                e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.Item.Selected && e.Item.Enabled)
            {
                using (SolidBrush b = new SolidBrush(ToDrawing(UiTheme.SoftHighlightBg)))
                    e.Graphics.FillRectangle(b, 5, 2, e.Item.Width - 10, e.Item.Height - 4);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled)
                e.Item.ForeColor = ToDrawing(UiTheme.TextMuted);
            else
                e.Item.ForeColor = e.Item.Selected ? ToDrawing(UiTheme.Accent) : ToDrawing(UiTheme.TextPrimary);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(ToDrawing(UiTheme.SoftHighlightBg)))
                e.Graphics.DrawLine(p, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = ToDrawing(UiTheme.TextSecondary);
            base.OnRenderArrow(e);
        }
    }
}
