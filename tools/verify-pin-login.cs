#if SRPREC_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using SRLogbook;

// The test binary never links the OS credential store or native message dialogs.
// The application and its production authentication code use these in-memory doubles.
namespace SRLogbook
{
    public static class SecretStore
    {
        static readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        public static bool Save(string key, string value) { Data[key] = value; return true; }
        public static string Load(string key) { string value; return Data.TryGetValue(key, out value) ? value : null; }
        public static void Delete(string key) { Data.Remove(key); }
    }
    public static class Msg
    {
        public static string Last;
        public static DialogResult Show(string text, string caption = "", MessageBoxButtons buttons = MessageBoxButtons.OK,
            MessageBoxIcon icon = MessageBoxIcon.None)
        {
            Last = text;
            return DialogResult.OK;
        }
    }
}

internal class PinPolicyTest
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Get(MainForm f, string key) { return typeof(MainForm).GetField(key, Flags).GetValue(f); }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    [STAThread]
    static int Main(string[] args)
    {
        Ui.EnableHighDpi();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string scenario = args[0];
        Console.WriteLine("Testing " + scenario);
        bool valid = scenario == "valid";
        bool wrong = scenario == "wrong-pin";
        int loginCalls = 0, otherCalls = 0;
        string root = AppDomain.CurrentDomain.BaseDirectory;
        GitHubSync.SaveConfig(root, new SyncConfig { owner = "fixture-owner", repo = "fixture-team", branch = "main",
            path = "sync/research_log.json", scope = "entries,categories" });
        RememberedLogin.ResetFailures(root);
        if (!RememberedLogin.Save("fixture-user", "mock-only", "123456")) throw new Exception("Fixture failed");
        using (var verificationStarted = new ManualResetEvent(false))
        using (var allowResponse = new ManualResetEvent(false))
        using (var f = new MainForm())
        {
            GitHubSync.RequestForTests = (method, url, token, body, accept) => {
                if (method == "GET" && url == "https://api.github.com/user" && token == "mock-only")
                {
                    Interlocked.Increment(ref loginCalls);
                    verificationStarted.Set();
                    if (!allowResponse.WaitOne(15000)) throw new TimeoutException("Test UI did not resume");
                    if (scenario == "expired") throw new GitHubApiException(401, "fixture");
                    if (scenario == "temporary") throw new GitHubApiException(503, "fixture");
                    if (scenario == "offline") throw new TimeoutException("fixture");
                    if (scenario == "mismatch") return "{\"login\":\"other-account\"}";
                    if (scenario == "malformed") return "{\"login\":null}";
                    return "{\"login\":\"FIXTURE-USER\"}";
                }
                Interlocked.Increment(ref otherCalls);
                return method == "GET" ? "[]" : "{}";
            };
            Exception problem = null;
            bool finished = false, inspected = false;
            f.Shown += delegate {
                var timer = new System.Windows.Forms.Timer { Interval = 30 };
                var sw = Stopwatch.StartNew();
                timer.Tick += delegate {
                    try
                    {
                        if (sw.ElapsedMilliseconds > 25000) throw new TimeoutException("PIN UI stalled");
                        if (!inspected && verificationStarted.WaitOne(0))
                        {
                            inspected = true;
                            Check((bool)Get(f, "authBusy") && Get(f, "sessionLogin") == null &&
                                Get(f, "sessionToken") == null, "No session before the identity response");
                            Check(!(bool)((Button)Get(f, "unlockButton")).Enabled, "A second unlock cannot race");
                            Check(otherCalls == 0, "No team request before identity verification");
                            allowResponse.Set();
                        }
                        if ((bool)Get(f, "authBusy") || (bool)Get(f, "teamLoading")) return;
                        timer.Stop();
                        Check(loginCalls == (wrong ? 0 : 1) && (wrong || inspected), "Expected server verification count");
                        if (valid)
                        {
                            Check((string)Get(f, "sessionLogin") == "FIXTURE-USER" &&
                                  (string)Get(f, "sessionToken") == "mock-only", "Matching live identity accepted");
                        }
                        else
                        {
                            Check(Get(f, "sessionLogin") == null && Get(f, "sessionToken") == null,
                                  "Rejected sign-in retains no active session");
                            Check(otherCalls == 0 && !((Button)Get(f, "teamRefreshButton")).Enabled,
                                  "No team access on rejected sign-in");
                            if (!wrong) Check(Msg.Last != null && !Msg.Last.Contains("mock-only"), "Safe error feedback");
                            if (scenario == "expired")
                                Check(((TextBox)Get(f, "loginTokenBox")).Visible && !(bool)Get(f, "savedLoginExists"),
                                      "Expired token prompts for new sign-in");
                            if (scenario == "temporary" || scenario == "offline")
                                Check((bool)Get(f, "savedLoginExists"), "Network failure allows a later retry");
                        }
                        Check(RememberedLogin.Exists() && RememberedLogin.Failures(root) == (wrong ? 1 : 0),
                              "Only a wrong PIN consumes a local attempt");
                        finished = true;
                    }
                    catch (Exception e) { problem = e; }
                    timer.Stop();
                    timer.Dispose();
                    allowResponse.Set();
                    if (!finished) { Console.Error.WriteLine(problem.Message); Environment.Exit(1); }
                    f.Close();
                };
                ((TextBox)Get(f, "loginPinBox")).Text = wrong ? "123457" : "123456";
                ((Button)Get(f, "unlockButton")).PerformClick();
                timer.Start();
            };
            Application.Run(f);
            if (problem != null) Console.Error.WriteLine(problem.Message);
            return finished && problem == null ? 0 : 1;
        }
    }
}
#endif
