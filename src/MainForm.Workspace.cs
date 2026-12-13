using System;
using System.IO;
using System.Windows.Forms;

namespace SRLogbook
{
    public partial class MainForm
    {
        // Keep header and Local Records in lockstep. Legacy workspace metadata is
        // deliberately not changed; existing research log entries still resolve as before.
        private void ChangeWorkspace() { ChooseProgressFolder(); }
    }
}
