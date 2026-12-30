using System;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CondorSplitter
{
    public partial class MainForm
    {
        private const string Project = "JBlyth/Condor-UDP-Splitter";
        private const string ProjectUrl = "https://github.com/" + Project;
        private const string Api = "https://api.github.com/repos/" + Project + "/releases/latest";
        private System.Threading.CancellationTokenSource activeCheck;

        // Substitute the HTTP handler, dialog and browser in offline regression tests.
        internal Func<HttpMessageHandler> NewHandler = () => new HttpClientHandler
            { AllowAutoRedirect = false, UseCookies = false };
        internal Action<string> Browse = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        internal Func<string, MessageBoxButtons, DialogResult> Prompt = (text,buttons) =>
            MessageBox.Show(text, "Condor UDP Splitter", buttons, MessageBoxIcon.Information);

        private void AddSupportCommands()
        {
            var check = Commands.Items.Add(updateLink.Text);
            check.Click += async (s,e) => await CheckRelease(check);
            var help = Commands.Items.Add(helpLink.Text, null, (s,e) => Visit(ProjectUrl + "#readme"));
            updateLink.LinkClicked += (s,e) => check.PerformClick();
            helpLink.LinkClicked += (s,e) => help.PerformClick();
        }

        private void Visit(string url)
        {
            try { Browse(url); }
            catch (Exception)
            {
                Prompt("Could not open your browser. Open this address manually:\n\n" + url +
                       "\n\nOffline help is in Readme.txt beside the splitter.",MessageBoxButtons.OK);
            }
        }

        [DataContract]
        private sealed class Release
        {
            [DataMember(Name="tag_name")] public string Tag { get; set; }
            [DataMember(Name="prerelease")] public bool Preview { get; set; }
            [DataMember(Name="draft")] public bool Draft { get; set; }
        }

        private async Task<Version> Latest(System.Threading.CancellationToken token)
        {
            using (var client = new HttpClient(NewHandler()))
            {
                client.MaxResponseContentBufferSize = 1024 * 1024;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("CondorSplitter/" +
                    typeof(MainForm).Assembly.GetName().Version.ToString(3));
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                using (var response = await client.GetAsync(Api,token).ConfigureAwait(false))
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
                    response.EnsureSuccessStatusCode();
                    using (var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        var info = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(body);
                        var tag = info?.Tag ?? "";
                        if (tag.StartsWith("v",StringComparison.OrdinalIgnoreCase)) tag = tag.Substring(1);
                        Version v;
                        if (info == null || info.Draft || info.Preview || !Version.TryParse(tag,out v) || v.Build < 0)
                            throw new FormatException();
                        return new Version(v.Major,v.Minor,v.Build,Math.Max(0,v.Revision));
                    }
                }
            }
        }

        private async Task CheckRelease(ToolStripItem command)
        {
            if (activeCheck != null || released) return;
            command.Enabled = updateLink.Enabled = false;
            command.Text = updateLink.Text = "Checking for updates…";
            using (var cancel = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                activeCheck = cancel;
                try
                {
                    Version latest;
                    try { latest = await Task.Run(() => Latest(cancel.Token)); }
                    catch (Exception)
                    {
                        if (!released) Prompt("Could not check GitHub for updates. Please try again later.",
                            MessageBoxButtons.OK);
                        return;
                    }
                    if (released) return;
                    if (latest == null)
                    {
                        Prompt("No public release was found on GitHub. Please try again later.", MessageBoxButtons.OK);
                        return;
                    }
                    var installed = typeof(MainForm).Assembly.GetName().Version;
                    string details = "Installed version   " + installed.ToString(3) +
                        "\nLatest release      " + (latest.Revision == 0 ? latest.ToString(3) : latest.ToString()) + "\n\n";
                    if (latest <= installed)
                        Prompt(details + "No newer release is available.", MessageBoxButtons.OK);
                    else if (Prompt(details + "Open the release page in your browser to download the update?",
                        MessageBoxButtons.YesNo) == DialogResult.Yes)
                        Visit(ProjectUrl + "/releases/latest");
                }
                finally
                {
                    activeCheck = null;
                    if (!released)
                    {
                        command.Text = updateLink.Text = "Check for updates";
                        command.Enabled = updateLink.Enabled = true;
                    }
                }
            }
        }
    }
}
