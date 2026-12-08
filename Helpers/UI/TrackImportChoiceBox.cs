using System;
using System.Drawing;
using System.Windows.Forms;
using static GeoTagNinja.Helpers.UI.HelperControlAndMessageBoxHandling;

namespace GeoTagNinja.Helpers.UI;

/// <summary>
///     The WinForms question asked once a track import has found positions: "N positions have been found."
///     with Cancel, Review and Apply. Review opens the list of what would change, again with Apply and Cancel.
/// </summary>
internal static class TrackImportChoiceBox
{
    /// <returns>True when the positions should be applied.</returns>
    internal static bool Ask(int positionCount,
                             string reviewText)
    {
        Form owner = View.Forms.FrmMainApp.Instance;
        if (owner is { InvokeRequired: true })
        {
            return (bool)owner.Invoke(method: new Func<bool>(() =>
                Ask(positionCount: positionCount, reviewText: reviewText)));
        }

        string caption = ReturnControlText(controlName: "FrmImportExportGpx", fakeControlType: FakeControlTypes.Form);
        string cancelText = ReturnControlText(controlName: "Generic_Cancel", fakeControlType: FakeControlTypes.Button);
        string reviewCaption = ReturnControlText(controlName: "Generic_Review", fakeControlType: FakeControlTypes.Button);
        string applyText = ReturnControlText(controlName: "Generic_Apply", fakeControlType: FakeControlTypes.Button);
        string message = string.Format(
            format: ReturnControlText(controlName: "mbx_FrmImportExportGpx_PositionsFound",
                fakeControlType: FakeControlTypes.MessageBox),
            arg0: positionCount);

        // Cancel answers DialogResult.Cancel, Review "Retry" (it only has to differ), Apply "OK".
        DialogResult choice = ShowDialog(caption: caption, message: message, reviewText: null,
            cancelText: cancelText, secondText: reviewCaption, secondResult: DialogResult.Retry,
            applyText: applyText);
        if (choice != DialogResult.Retry)
        {
            return choice == DialogResult.OK;
        }

        // Review: Apply closes with OK, Cancel with Cancel; either way the question is settled.
        choice = ShowDialog(caption: caption, message: message, reviewText: reviewText,
            cancelText: cancelText, secondText: null, secondResult: DialogResult.None,
            applyText: applyText);
        return choice == DialogResult.OK;
    }

    private static DialogResult ShowDialog(string caption,
                                           string message,
                                           string reviewText,
                                           string cancelText,
                                           string secondText,
                                           DialogResult secondResult,
                                           string applyText)
    {
        using Form form = new()
        {
            Text = caption,
            FormBorderStyle = reviewText == null ? FormBorderStyle.FixedDialog : FormBorderStyle.Sizable,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = reviewText != null,
            ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = reviewText == null ? new Size(width: 420, height: 130) : new Size(width: 720, height: 460)
        };

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(all: 8)
        };

        // right to left, so added in the reverse of the order they appear: Cancel [Review] Apply
        Button btnApply = new() { Text = applyText, DialogResult = DialogResult.OK, AutoSize = true };
        Button btnSecond = secondText == null
            ? null
            : new Button { Text = secondText, DialogResult = secondResult, AutoSize = true };
        Button btnCancel = new() { Text = cancelText, DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.Add(value: btnApply);
        if (btnSecond != null)
        {
            buttons.Controls.Add(value: btnSecond);
        }

        buttons.Controls.Add(value: btnCancel);
        form.Controls.Add(value: buttons);

        if (reviewText == null)
        {
            form.Controls.Add(value: new Label
            {
                Text = message,
                Dock = DockStyle.Fill,
                Padding = new Padding(all: 12),
                TextAlign = ContentAlignment.MiddleLeft
            });
        }
        else
        {
            form.Controls.Add(value: new TextBox
            {
                Text = reviewText,
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                SelectionStart = 0,
                SelectionLength = 0
            });
        }

        // the fill control must sit below the button bar in z-order
        form.Controls.SetChildIndex(child: buttons, newIndex: 0);
        form.AcceptButton = btnApply;
        form.CancelButton = btnCancel;
        ThemeHelper.ApplyTo(control: form);
        return form.ShowDialog(owner: View.Forms.FrmMainApp.Instance);
    }
}
