using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickInsert.UI
{
    /// <summary>
    /// 简洁的预设名称输入弹窗（用于新建、重命名与复制预设）。
    /// </summary>
    internal sealed class PresetNameDialog : Form
    {
        private readonly TextBox _nameTextBox;
        private readonly Label _errorLabel;

        public string PresetName
        {
            get { return _nameTextBox.Text.Trim(); }
        }

        public PresetNameDialog(string title, string prompt, string initialValue)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = UiTheme.CardBack;
            Font = UiTheme.CreateFont(9.5f, FontStyle.Regular);
            ClientSize = new Size(380, 152);

            Label promptLabel = new Label();
            promptLabel.Text = prompt;
            promptLabel.ForeColor = UiTheme.TextPrimary;
            promptLabel.Location = new Point(20, 18);
            promptLabel.AutoSize = true;

            _nameTextBox = new TextBox();
            _nameTextBox.Text = initialValue ?? string.Empty;
            _nameTextBox.Location = new Point(20, 44);
            _nameTextBox.Size = new Size(340, 26);
            _nameTextBox.MaxLength = 32;

            _errorLabel = new Label();
            _errorLabel.ForeColor = UiTheme.DangerText;
            _errorLabel.Location = new Point(20, 76);
            _errorLabel.AutoSize = true;
            _errorLabel.Text = string.Empty;

            Button okButton = new Button();
            okButton.Text = "确定";
            okButton.Size = new Size(84, 30);
            okButton.Location = new Point(184, 106);
            UiTheme.StylePrimaryButton(okButton);
            okButton.Click += OnOkClicked;

            Button cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.Size = new Size(84, 30);
            cancelButton.Location = new Point(276, 106);
            UiTheme.StyleSecondaryButton(cancelButton);
            cancelButton.DialogResult = DialogResult.Cancel;

            Controls.Add(promptLabel);
            Controls.Add(_nameTextBox);
            Controls.Add(_errorLabel);
            Controls.Add(okButton);
            Controls.Add(cancelButton);

            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        private void OnOkClicked(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_nameTextBox.Text))
            {
                _errorLabel.Text = "预设名称不能为空。";
                _nameTextBox.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
