using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartZapretHost
{
    class DarkTrayRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(14, 16, 22)))
                e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(36, 42, 58)))
                e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.Item.Selected && e.Item.Enabled)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 34, 48)))
                    e.Graphics.FillRectangle(b, 5, 2, e.Item.Width - 10, e.Item.Height - 4);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled)
                e.Item.ForeColor = Color.FromArgb(110, 120, 140);
            else
                e.Item.ForeColor = e.Item.Selected ? Color.FromArgb(56, 189, 248) : Color.FromArgb(236, 240, 248);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(30, 36, 50)))
                e.Graphics.DrawLine(p, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.FromArgb(130, 145, 170);
            base.OnRenderArrow(e);
        }
    }
}
