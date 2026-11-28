namespace Saobracaj.Planiranje.Forme
{
    partial class frmOPPonude
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                odlozeno.Dispose();
                if (components != null) components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.SuspendLayout();
            // 
            // frmOPPonude
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1500, 900);
            this.Name = "frmOPPonude";
            this.Text = "Planiranje · Ponude kupcima";
            this.Load += new System.EventHandler(this.frmOPPonude_Load);
            this.ResumeLayout(false);

        }

        #endregion
    }
}
