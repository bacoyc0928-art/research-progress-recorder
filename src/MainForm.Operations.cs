using System;
using System.IO;
using System.Windows.Forms;

namespace SRLogbook
{
    public partial class MainForm
    {
        // UI-thread operation gate shared by the sidebar and all six pages. Team refresh,
        // news and read-only list fetches remain independent and never block local browsing.
        private bool authBusy, postBusy, helpBusy, updateBusy, historyBusy, newsBusy;
        private int postRequest;
        private Button teamRefreshButton, teamMergeButton;
        private bool updateRestart;
        private bool RemoteBusy { get { return syncBusy || authBusy || postBusy || helpBusy || updateBusy; } }

        private void UpdateActionGates()
        {
            bool signed = !Program.LocalOnly && !string.IsNullOrEmpty(sessionToken);
            bool ready = signed && !RemoteBusy;
            bool canAuthenticate = !Program.LocalOnly && !authBusy && !updateBusy;
            foreach (Control c in new Control[] { loginButton, loginTokenBox, rememberCheck, loginShowButton,
                loginPinBox, unlockButton, forgetButton, usePinButton, useTokenButton })
                if (c != null) c.Enabled = canAuthenticate;
            if (updateButton != null) updateButton.Enabled = !Program.LocalOnly && !RemoteBusy && !historyBusy;
            if (logoutButton != null) logoutButton.Enabled = ready && !historyBusy;
            if (teamRefreshButton != null) teamRefreshButton.Enabled = ready && !teamLoading;
            if (teamMergeButton != null) teamMergeButton.Enabled = ready && !teamLoading;
            if (teamFlow != null) teamFlow.Enabled = ready && !teamLoading;
            if (btnWorkspaceHeader != null) btnWorkspaceHeader.Enabled = !syncBusy;
            if (chooseWorkButton != null) chooseWorkButton.Enabled = !syncBusy;
            if (postPublishButton != null) postPublishButton.Enabled = ready && !historyBusy;
            if (postHistoryButton != null) postHistoryButton.Enabled = ready && !historyBusy;
            if (postFlow != null) postFlow.Enabled = ready && !historyBusy;
            if (postComposer != null) postComposer.ReadOnly = !signed || updateBusy;
            if (helpEditor != null) helpEditor.ReadOnly = !signed || updateBusy;
            if (helpToolbarButtons != null) foreach (var button in helpToolbarButtons) button.Enabled = ready && !helpLoading;
            if (syncGroups != null) foreach (var group in syncGroups)
                foreach (var button in group) button.Enabled = ready;
        }

        private void SetTransferBusy(bool value)
        {
            syncBusy = value;
            UpdateActionGates();
        }

        private void SetPostBusy(bool value)
        {
            postBusy = value;
            if (value) ++postRequest; // A query begun before this action can no longer paint stale data.
            UpdateActionGates();
        }

        private async System.Threading.Tasks.Task<bool> EnsureTeamDestination(string token)
        {
            SyncConfig saved = GitHubSync.LoadConfig(appDir);
            if (GitHubSync.Configured(saved)) return true;
            string suggested = "";
            while (true)
            {
                suggested = Prompt.Show(this, Lang.T("连接团队仓库 / Connect a team repository"),
                    Lang.T("团队仓库：owner/repo 或 owner/repo@branch / Team repository: owner/repo or owner/repo@branch"), suggested);
                if (suggested == null) return false;
                SyncConfig chosen = GitHubSync.ParseDestination(suggested);
                if (chosen == null)
                {
                    Msg.Show("请输入 owner/repo 或 owner/repo@branch。 / Enter owner/repo or owner/repo@branch.", "GitHub");
                    continue;
                }
                await System.Threading.Tasks.Task.Run(() => GitHubSync.CheckBranchAccess(chosen.owner, chosen.repo, chosen.branch, token));
                GitHubSync.SaveConfig(appDir, chosen);
                return true;
            }
        }

        private void CompletedSignIn()
        {
            loginTokenBox.Clear();
            loginPinBox.Clear();
            loginTokenBox.UseSystemPasswordChar = true;
            loginShowButton.Text = Lang.T("显示 / Show");
            UpdateLoginUi();
            if (pageIndex == 1) RefreshPostsPage();
            if (pageIndex == 4) RefreshSyncPage();
            if (pageIndex == 5 && !helpDirty) LoadHelpFromGitHub(false);
            RefreshTeamPage();
            RefreshNews();
            StartNewsTimer();
        }

        private bool IsCurrentSession(string token)
        {
            return !IsDisposed && !Disposing && !string.IsNullOrEmpty(token)
                && string.Equals(token, sessionToken, StringComparison.Ordinal);
        }

        private bool PrepareExit()
        {
            if (postComposer != null && !string.IsNullOrWhiteSpace(postComposer.Text) &&
                Msg.Show("Quick Post 还有未发送的内容。放弃草稿并退出？ / Discard the unsent Quick Post draft and exit?",
                    "Quick Post", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
            try
            {
                if (saveTimer != null) saveTimer.Stop();
                SaveCurrent();
                if (helpDirty && helpEditor != null) SaveHelpDraft();
                return true;
            }
            catch (Exception ex)
            {
                Msg.Show("保存失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private void ClosingWorkspace(object sender, FormClosingEventArgs e)
        {
            if (!updateRestart)
            {
                if (RemoteBusy)
                {
                    e.Cancel = true;
                    Msg.Show("正在处理操作，请稍后再退出。 / Wait for the current operation to finish before closing.",
                        "SRPRecorder2027", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (!PrepareExit()) { e.Cancel = true; return; }
            }
            StopNewsTimer();
            ++postRequest;
            sessionToken = null;
            sessionLogin = null;
            AppPaths.ClearPublicTemp(appDir);
        }

        private static void DisposeCards(Control panel)
        {
            while (panel.Controls.Count != 0) panel.Controls[0].Dispose();
        }
    }
}
