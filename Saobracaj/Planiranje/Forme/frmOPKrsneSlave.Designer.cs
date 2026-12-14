namespace Saobracaj.Planiranje.Forme
{
    partial class frmOPKrsneSlave
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            if (disposing) podebljan?.Dispose();
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.SuspendLayout();
            //
            // frmOPKrsneSlave
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1300, 820);
            this.Name = "frmOPKrsneSlave";
            this.Text = "Planiranje · Krsne slave";
            this.ResumeLayout(false);

        }

        #endregion
    }
}
