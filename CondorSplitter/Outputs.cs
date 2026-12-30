using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

namespace CondorSplitter
{
    public partial class MainForm
    {
        internal sealed class Output
        {
            internal string Name, Interval, DefaultName;
            internal int Port;
            internal bool Enabled;
            internal Output(string name, int port, bool enabled = false, string interval = "Original")
            {
                if (port < 1 || port > 65535) throw new FormatException("Invalid output port.");
                Name = DefaultName = name;
                Port = port;
                Enabled = enabled;
                Interval = interval;
            }
            internal XElement ToXml(string kind)
            {
                return new XElement(kind, new XAttribute("name",Name), new XAttribute("port",Port),
                    new XAttribute("enabled",Enabled), new XAttribute("interval",Interval),
                    new XAttribute("default",DefaultName));
            }
            internal static Output Read(XElement item)
            {
                var name = (string)item.Attribute("name");
                var interval = (string)item.Attribute("interval");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(interval))
                    throw new FormatException("Missing output name or interval.");
                return new Output(name, int.Parse((string)item.Attribute("port") ?? ""),
                    bool.Parse((string)item.Attribute("enabled") ?? ""), interval)
                    { DefaultName = (string)item.Attribute("default") ?? name };
            }
        }

        private readonly List<Output> outputs = new List<Output>();
        private readonly List<Output> removed = new List<Output>();
        internal readonly List<Button> RemoveButtons = new List<Button>();
        internal ContextMenuStrip AddMenu;
        private bool rebuilding;
        internal Label[] portValues, intervalValues;
        private readonly Label incomingValue = new Label { Visible = false };
        private int Px(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private void LoadPorts()
        {
            var legacy = Path.Combine(Path.GetDirectoryName(settings),"Ports.txt");
            if (File.Exists(settings))
            {
                var root = XElement.Load(settings);
                if (root.Name != "routes") throw new FormatException();
                sourceName.Text = (string)root.Attribute("source") ?? "";
                port0.Value = int.Parse((string)root.Attribute("input") ?? "");
                outputs.AddRange(root.Elements("output").Select(Output.Read));
                removed.AddRange(root.Elements("removed").Select(Output.Read));
                if (outputs.Count == 0) throw new FormatException("No outputs saved.");
            }
            else if (File.Exists(legacy))
            {
                string[] lines = File.ReadAllLines(legacy);
                if (lines.Length != 1 && lines.Length != 7 && lines.Length != 8) throw new FormatException();
                string[] parts = lines[0].Split(',');
                string[] names = {"XCSoar","CoTASA","CoMoMap","FFB-Bridge","Extra 1","Extra 2"};
                var intervals = lines.Length == 8 ? lines[7].Split(',') : Enumerable.Repeat("Original",6).ToArray();
                if ((parts.Length != 13 && parts.Length != 3) || intervals.Length != 6) throw new FormatException();
                port0.Value = int.Parse(parts[0]);
                sourceName.Text = port0.Value == 55276 ? "CoTASA" : "Condor 3";
                if (parts.Length == 3)
                {
                    outputs.Add(new Output("XCSoar",55278,true));
                    outputs.Add(new Output("CoTASA",int.Parse(parts[1]),true));
                    outputs.Add(new Output("CoMoMap",int.Parse(parts[2]),true));
                }
                else for (int i=0; i<6; i++)
                {
                    var row = new Output(names[i],int.Parse(parts[2*i+1]),bool.Parse(parts[2*i+2]),intervals[i]);
                    if (lines.Length >= 7 && !string.IsNullOrWhiteSpace(lines[i+1])) row.Name = lines[i+1];
                    outputs.Add(row);
                }
            }
            else
            {
                outputs.Add(new Output("XCSoar",55280,true));
                outputs.Add(new Output("CoMoMap",55279,true));
                outputs.Add(new Output("CoTASA",55277,true));
                outputs.Add(new Output("FFB-Bridge",55278));
            }
            BuildRows();
        }

        private void CaptureRows()
        {
            for (int i=1; i<Ports.Length; i++)
            {
                var row = outputs[i-1];
                row.Name = string.IsNullOrWhiteSpace(Titles[i].Text) ? row.DefaultName : Titles[i].Text.Trim();
                row.Port = (int)Ports[i].Value;
                row.Interval = Intervals[i].Text.Trim();
                row.Enabled = Routes[i].Checked;
            }
        }

        private void SavePorts()
        {
            CaptureRows();
            var root = new XElement("routes", new XAttribute("source",sourceName.Text),
                new XAttribute("input",(int)port0.Value), outputs.Select(r=>r.ToXml("output")),
                removed.Select(r=>r.ToXml("removed")));
            var text = root.ToString();
            if (File.Exists(settings) && File.ReadAllText(settings) == text) return;
            var temp = settings + ".tmp";
            File.WriteAllText(temp,text);
            if (File.Exists(settings)) File.Replace(temp,settings,null);
            else File.Move(temp,settings);
        }

        private void OfferOutputs()
        {
            AddMenu.Items.Clear();
            AddMenu.Items.Add("New application", null, (s,e)=>AddRow(null));
            if (removed.Count > 0) AddMenu.Items.Add(new ToolStripSeparator());
            foreach (var item in removed)
            {
                string label = "Restore " + item.Name.Replace("&","&&") + "  (" + item.Port + ")";
                AddMenu.Items.Add(label,null,(s,e)=>AddRow(item));
            }
            AddMenu.Show(addOutput,0,addOutput.Height);
        }

        private void AddRow(Output saved)
        {
            if (Current != null) return;
            CaptureRows();
            if (saved == null)
            {
                var used = new HashSet<int>(outputs.Concat(removed).Select(r=>r.Port)) { (int)port0.Value };
                int free = Enumerable.Range(55280,65535-55280+1).Concat(Enumerable.Range(1024,55280-1024))
                    .FirstOrDefault(n=>!used.Contains(n));
                if (free == 0) { Report("Fault","No unused port available."); return; }
                saved = new Output("New application",free);
            }
            else removed.Remove(saved);
            saved.Enabled = false;
            outputs.Add(saved);
            BuildRows();
            int index = outputs.Count;
            rowsPanel.ScrollControlIntoView(Titles[index]);
            Titles[index].Focus();
            Titles[index].SelectAll();
        }

        private void RemoveRow(Output row)
        {
            if (Current != null) return;
            CaptureRows();
            outputs.Remove(row);
            removed.Add(row);
            BuildRows();
        }

        private void BuildRows()
        {
            rebuilding = true;
            SuspendLayout();
            rowsPanel.SuspendLayout();
            rowsPanel.AutoScrollPosition = Point.Empty;
            while (rowsPanel.Controls.Count > 0) rowsPanel.Controls[0].Dispose();
            RemoveButtons.Clear();
            int size = outputs.Count+1;
            Ports = new NumericUpDown[size]; Ports[0]=port0;
            Titles = new TextBox[size]; Titles[0]=sourceName;
            Routes = new CheckBox[size];
            Intervals = new ComboBox[size];
            Hz = new Label[size]; Hz[0]=hz0;
            counts = new Label[size]; counts[0]=count0;
            errors = new Label[size]; errors[0]=error0;
            rates = new double[size];
            sampleCounts = new long[size];
            portValues = new Label[size];
            portValues[0] = incomingValue;
            intervalValues = new Label[size];
            int height = Px(32);
            for (int i=1; i<size; i++)
            {
                var row = outputs[i-1];
                var on = Routes[i] = new CheckBox { FlatStyle=FlatStyle.Flat, ForeColor=Color.FromArgb(0,88,90), Checked=row.Enabled, AccessibleName="Enable " + row.Name };
                var title = Titles[i] = new TextBox { Text=row.Name, BorderStyle=BorderStyle.FixedSingle, AccessibleName="Output " + i + " name" };
                var port = Ports[i] = new NumericUpDown { Minimum=1, Maximum=65535, Value=row.Port, AccessibleName=row.Name+" port" };
                var interval = Intervals[i] = new ComboBox { AccessibleName=row.Name+" interval in milliseconds" };
                interval.Items.AddRange(new object[]{"Original","10","20","25","40","50","100","200","500","1000"});
                interval.Text=row.Interval;
                var remove = new Button { Text="Remove", AccessibleName="Remove " + row.Name, FlatStyle=FlatStyle.System };
                RemoveButtons.Add(remove);
                remove.Click += (s,e)=>RemoveRow(row);
                on.CheckedChanged += ClearInputError;
                interval.TextChanged += ClearInputError;
                port.ValueChanged += ClearInputError;
                int y = (i-1)*height;
                Place(on,16,y,21);
                Place(title,39,y,168);
                Place(port,214,y,80);
                Place(interval,304,y,100);
                Place(portValues[i]=new Label{Visible=false},214,y+Px(2),80);
                Place(intervalValues[i]=new Label{Visible=false},304,y+Px(2),105);
                Place(Hz[i]=new Label(),415,y+Px(2),76);
                Place(counts[i]=new Label{AutoEllipsis=true,Text="0"},495,y+Px(2),96);
                Place(errors[i]=new Label{AutoEllipsis=true,Text="0"},594,y+Px(2),60);
                Place(remove,654,y,74);
            }
            rowsPanel.ResumeLayout(true);
            int delta = Math.Max(1,Math.Min(6,outputs.Count))*height - rowsPanel.Height;
            rowsPanel.Height += delta;
            foreach (Control c in new Control[]{addOutput,info,startHidden,exitWithSim,updateLink,helpLink,warning,action})
                c.Top += delta;
            ClientSize = new Size(ClientSize.Width,ClientSize.Height+delta);
            SetEditing(true);
            ResumeLayout(true);
            rebuilding = false;
            ResetRates();
            count0.Text=error0.Text="0";
            stoppedCount=0;
            if (ready) { Report("Stopped","Stopped",""); QueuePlacement(); }
        }

        private void Place(Control control,int x,int y,int width)
        {
            control.SetBounds(Px(x),y,Px(width),Px(26));
            control.TabIndex=rowsPanel.Controls.Count;
            rowsPanel.Controls.Add(control);
        }
    }
}
