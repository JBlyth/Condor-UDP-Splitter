using System;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Forms;
using CondorSplitter;

namespace Tests
{
    internal static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
        static void CheckDpi(IntPtr window)
        {
            Check(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(window),new IntPtr(-4)), "Window is not per-monitor V2");
        }
        static string folder, cfg, options;
        static string Saved => Path.Combine(folder,"Routes.xml");
        static readonly IPAddress local = IPAddress.Loopback;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
        }

        static void Wait(int ms)
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(5); } while (watch.ElapsedMilliseconds < ms);
        }

        static void Until(Func<bool> test, string label, int timeout = 5000)
        {
            var sw = Stopwatch.StartNew();
            while (!test()) { Check(sw.ElapsedMilliseconds < timeout, label); Wait(30); }
        }

        static UdpClient Listener(int port = 0)
        {
            var u = new UdpClient { ExclusiveAddressUse = true };
            u.Client.ReceiveTimeout = 1500;
            u.Client.Bind(new IPEndPoint(local, port));
            return u;
        }

        static void Receive(UdpClient receiver, byte[] expected, int port)
        {
            IPEndPoint from = null;
            var got = receiver.Receive(ref from);
            Check(from.Address.Equals(local) && from.Port == port && got.SequenceEqual(expected), "payload or source");
        }

        static MainForm Open(bool hidden = false, string sim = "UnusedSim")
        {
            var f = new MainForm(folder, hidden, null, sim);
            f.Show();
            Wait(100);
            return f;
        }

        static void CheckLinks(MainForm f)
        {
            foreach (var link in new[]{f.updateLink,f.helpLink})
            {
                var row=link==f.updateLink ? f.startHidden : f.exitWithSim;
                Check(link.Visible && link.TabStop && link.Top==row.Top && link.Left>=row.Right &&
                    Math.Abs(link.Right-f.action.Right)<=2 && link.Bottom<=f.action.Top &&
                    link.GetPreferredSize(Size.Empty).Width<=link.Width &&
                    link.GetPreferredSize(Size.Empty).Height<=link.Height,"link placement "+link.Name+" "+link.Bounds+" "+row.Bounds);
            }
        }

        static void Picture(MainForm f, string name)
        {
            CheckLinks(f);
            bool edit=f.Current==null;
            Check(f.ClientSize.Width<=Math.Ceiling(754*f.DeviceDpi/96.0),"compact width");
            Check(f.warning.Visible==(f.warning.Text.Length!=0) && f.info.Visible==(!edit && !f.warning.Visible),
                "only show the applicable footer");
            if(f.info.Visible) Check(f.info.PreferredWidth<=f.info.Width && !f.addOutput.Visible,"running guidance");
            Check(f.rowsPanel.Bottom<=f.startHidden.Top && f.exitWithSim.Bottom<=f.action.Top,"compact footer");
            foreach (var label in new[]{f.input,f.hzHead,f.intervalHead,f.head2,f.head3,f.head1})
                Check(label.PreferredWidth<=label.Width,"heading too narrow "+label.Name+" "+label.PreferredWidth+" vs "+label.Width);
            for(int i=0;i<f.Ports.Length;i++)
            {
                Check(f.Ports[i].Visible==edit && f.portValues[i].Visible!=edit &&
                    (edit || f.portValues[i].Text==f.Ports[i].Value.ToString()),"port display");
                Check(f.Titles[i].ForeColor==f.ForeColor && f.Titles[i].BackColor==Color.White,"name contrast");
                if(i==0) continue;
                Check(f.Routes[i].Enabled && f.Routes[i].AutoCheck==edit && f.Routes[i].TabStop==edit,"route lock");
                Check(f.Intervals[i].Visible==edit && f.intervalValues[i].Visible!=edit &&
                    (edit || f.intervalValues[i].Text==f.Intervals[i].Text),"interval display");
                Check(f.RemoveButtons[i-1].Visible==edit && f.Titles[i].Right<=(edit?f.Ports[i].Left:f.portValues[i].Left) &&
                    f.counts[i].Right<=f.errors[i].Left && f.errors[i].Right<=f.rowsPanel.ClientSize.Width,"column layout");
            }
            Console.WriteLine("PASS compact layout and readable locked/editable controls "+name+" at "+f.DeviceDpi+" DPI");
            using (var bmp = new Bitmap(f.Width,f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0,0,f.Width,f.Height));
                bmp.Save(Path.Combine(folder, name + ".png"));
            }
        }

        static void Clocks()
        {
            long ticks = Stopwatch.Frequency;
            foreach (int rate in new[] { 10, 20, 50, 100, 125 })
            foreach (int ms in new[] { 0, 1, 10, 20, 25, 37, 40, 50, 100, 200, 500, 1000 })
            {
                var gate = new OutputClock(ms);
                int passes = 0;
                for (int i = 0; i < rate * 60; ++i)
                    if (gate.Take(ticks + i * ticks / rate)) passes++;
                double expected = 60 * (ms == 0 ? rate : Math.Min(rate,1000.0/ms));
                Check(Math.Abs(passes-expected) <= 1, $"source {rate}, interval {ms}, got {passes}, expected {expected}");
            }
            var jitter = new OutputClock(10);
            for (int i=0;i<400;i++)
            {
                long arrival = i * 20 + (i % 2 == 1 ? 16 : 0);
                Check(jitter.Take(arrival*ticks/1000),"uneven arrival at " + i);
            }
            var paused = new OutputClock(50);
            Check(paused.Take(0) && !paused.Take(ticks/50) && paused.Take(9*ticks)
                && !paused.Take(9*ticks+1), "no replay after pause");
            Console.WriteLine("PASS 60 simulated one-minute timing cases, fractional ratios, slow sources and pause");
        }

        static void Rates()
        {
            // Seven-line v1.3.1 settings with custom names and all six outputs active.
            File.WriteAllLines(cfg,new[]{"55340,55341,True,55342,True,55343,True,55344,True,55345,True,55346,True",
                "XCSoar","CoTASA","CoMoMap","FFB-Bridge","Flight recorder","Motion rig"});
            string[] values = {null,"50","100","200","Original","37","10"};
            using (var initial = Open())
            {
                Check(initial.Intervals.Skip(1).All(c=>c.Text=="Original"),"v1.3.1 upgrade default");
                initial.action.PerformClick();
                foreach (string bad in new[]{"","0","-5","2.5","abc","2147483648"})
                {
                    initial.Intervals[1].Text=bad;
                    initial.action.PerformClick();
                    Check(initial.State=="Fault" && initial.Current==null,"invalid interval " + bad);
                }
                for(int i=1;i<=6;i++)
                {
                    Check(initial.Intervals[i].Enabled && initial.Intervals[i].Items.Cast<string>().SequenceEqual(new[] {"Original","10","20","25","40","50","100","200","500","1000"}),"editable presets");
                    initial.Intervals[i].Text=values[i];
                }
                initial.Routes[5].Checked=false;
                initial.action.PerformClick();
                Check(initial.Current!=null && initial.Hz[5].Text=="—","disabled custom");
                initial.Close();
            }
            using(var f=Open())
            using(var sender=Listener())
            {
                Check(f.Titles[5].Text=="Flight recorder" && !f.Routes[5].Checked,"preserved route");
                for(int i=1;i<=6;i++) Check(f.Intervals[i].Text==values[i],"saved interval " + i);
                f.action.PerformClick();
                f.Routes[5].Checked=true;
                Picture(f,"Intervals");
                var endpoints=new UdpClient[7];
                try
                {
                    for(int i=1;i<=6;i++) endpoints[i]=Listener(55340+i);
                    f.action.PerformClick();
                    Check(f.Current!=null,"start rates " + f.warning.Text);
                    var dest=new IPEndPoint(local,55340);
                    int[] received=new int[7], last=new int[7];
                    var sw=Stopwatch.StartNew();
                    // Keep the sender independent of the Forms timer and screen captures.
                    var feeder=System.Threading.Tasks.Task.Run(()=>{
                        for (int seq=1;seq<=400;seq++)
                        {
                            long target=(seq-1)*Stopwatch.Frequency/50;
                            while(sw.ElapsedTicks < target)
                            {
                                if(target-sw.ElapsedTicks > Stopwatch.Frequency/60) Thread.Sleep(1);
                                else Thread.SpinWait(100);
                            }
                            sender.Send(BitConverter.GetBytes(seq),4,dest);
                        }
                    });
                    Wait(5400);
                    double[] expected={50,20,10,5,50,1000.0/37,50};
                    Console.WriteLine("Measured Hz (input, 50 ms, 100 ms, 200 ms, Original, 37 ms, 10 ms): " +
                        string.Join(" / ", f.Hz.Select(x=>x.Text)));
                    for (int i=0;i<=6;i++)
                        Check(Math.Abs(double.Parse(f.Hz[i].Text)-expected[i])<2.0,"live measured Hz " + i);
                    Check(Math.Abs(double.Parse(f.inputMs.Text)-20)<2,"measured input ms");
                    Picture(f,"Rates");
                    feeder.GetAwaiter().GetResult();
                    Until(()=>Interlocked.Read(ref f.Current.Counts[0])==400,"input count");
                    Wait(150);
                    for(int i=1;i<=6;i++)
                    {
                        IPEndPoint from=null;
                        while(endpoints[i].Available>0)
                        {
                            int seq=BitConverter.ToInt32(endpoints[i].Receive(ref from),0);
                            Check(seq>last[i] && seq<=400 && from.Port==55340,"duplicate, out of order or wrong source");
                            last[i]=seq;
                            received[i]++;
                        }
                        Check(received[i]==f.Current.Counts[i],"send counters vs actual receipts " + i);
                        Check(Math.Abs(received[i]-expected[i]*8)<=3,"actual output " + i + " received " + received[i]);
                    }
                    Check(received[4]==400,"Original loss");
                    Console.WriteLine("PASS observed packets over 400 inputs: "+string.Join(", ",received.Skip(1)));
                    Until(()=>f.State=="Waiting","pause");
                    Check(f.Hz.All(x=>double.Parse(x.Text)==0),"rates after pause");
                    sender.Send(BitConverter.GetBytes(401),4,dest);
                    for(int i=1;i<=6;i++) Receive(endpoints[i],BitConverter.GetBytes(401),55340);
                    Wait(150);
                    Check(endpoints.Skip(1).All(u=>u.Available==0),"replayed stale packets");
                    Console.WriteLine("PASS six independent live rates, presets, invalid entries, saved settings, disabled intervals, recovery and no replay");
                }
                finally { foreach(var u in endpoints) u?.Close(); }
            }
            File.Delete(cfg);
        }

        static void Choose(MainForm f,string choice)
        {
            f.addOutput.PerformClick();
            Wait(50);
            var item=f.AddMenu.Items.Cast<ToolStripItem>().First(i=>i.Text.StartsWith(choice));
            f.AddMenu.Close();
            item.PerformClick();
            Wait(50);
        }

        static void Routing()
        {
            using(var upstream=Listener(55277))
            using(var xc=Listener(55278))
            using(var map=Listener(55279))
            {
                var dest=new IPEndPoint(local,55276);
                byte[] sample=System.Text.Encoding.ASCII.GetBytes("MacCready=1.75\r\n");
                using(var direct=Listener())
                using(var profile=Listener(55280))
                using(var f=Open())
                {
                    Check(f.Current!=null && f.Ports.Length==5 && f.sourceName.Text=="Condor" &&
                        f.port0.Value==55276 && f.Ports[1].Value==55280 && f.Ports[2].Value==55279 &&
                        f.Ports[3].Value==55277 && f.Ports[4].Value==55278 && !f.Routes[4].Checked &&
                        f.Intervals.Skip(1).All(i=>i.Text=="Original"),"fresh ports");
                    direct.Send(sample,sample.Length,dest);
                    Receive(profile,sample,55276); Receive(map,sample,55276); Receive(upstream,sample,55276);
                    Check(xc.Available==0,"FFB should be off");
                    Until(()=>f.State=="Receiving","source receiving");
                    Picture(f,"Compact");
                    Check(f.Titles[1].Width>f.DeviceDpi*2,"running width reclaimed");
                    var routeClick = typeof(CheckBox).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    routeClick.Invoke(f.Routes[1], new object[]{EventArgs.Empty});
                    routeClick.Invoke(f.Routes[4], new object[]{EventArgs.Empty});
                    Check(f.Routes[1].Checked && !f.Routes[4].Checked,"running tick boxes changed");
                    f.action.PerformClick();
                    routeClick.Invoke(f.Routes[4], new object[]{EventArgs.Empty});
                    Check(f.Routes[4].Checked,"edit tick did not toggle");
                    f.action.PerformClick();
                    direct.Send(sample,sample.Length,dest);
                    Receive(xc,sample,55276); Receive(map,sample,55276);
                    Receive(profile,sample,55276); Receive(upstream,sample,55276);
                    Console.WriteLine("PASS direct 55276 to XCSoar 55280, CoMoMap 55279, CoTASA 55277 and optional FFB 55278");
                    f.Close();
                }
                var existing=File.ReadAllBytes(Saved);
                using(var f=Open())
                    Check(f.Routes[4].Checked && existing.SequenceEqual(File.ReadAllBytes(Saved)),"saved FFB lost");
                File.Delete(Saved);
                string legacy=string.Join(Environment.NewLine,new[]{
                    "55276,55278,True,55277,False,55279,True,55281,False,55282,False,55283,False",
                    "XCSoar","CoTASA","CoMoMap","FFB-Bridge","Pilot & map","Logger, test","Original,37,Original,20,100,500"});
                File.WriteAllText(cfg,legacy);
                File.WriteAllLines(options,new[]{"True","False"});
                var prefs=File.ReadAllText(options);
                using(var f=Open())
                {
                    Check(!f.Visible && f.Current!=null && f.sourceName.Text=="CoTASA","startup preserved");
                    f.Commands.Items[0].PerformClick();
                    f.action.PerformClick();
                    Check(f.addOutput.Visible && !f.sourceName.ReadOnly,"edit");
                    f.RemoveButtons[1].PerformClick();
                    Check(f.Titles[2].Text=="CoMoMap" && f.Ports[2].Value==55279 && f.sourceName.Text=="CoTASA","remove CoTASA");
                    Picture(f,"Manage");
                    f.action.PerformClick();
                    Check(!f.addOutput.Visible && f.sourceName.ReadOnly,"locked");
                    upstream.Send(sample,sample.Length,dest);
                    Receive(xc,sample,55276); Receive(map,sample,55276);
                    Check(upstream.Available==0,"no return to CoTASA");
                    f.Close();
                }
                using(var f=Open())
                {
                    f.Commands.Items[0].PerformClick();
                    Check(f.Ports.Length==6 && f.Titles[4].Text=="Pilot & map" && f.Intervals[4].Text=="100","persist removal and neighbour");
                    f.action.PerformClick();
                    f.sourceName.Text="CoTASA & simulator";
                    Choose(f,"Restore CoTASA");
                    Check(f.Ports[6].Value==55277 && f.Intervals[6].Text=="37" && !f.Routes[6].Checked,"restore disabled");
                    Choose(f,"New application");
                    Check(f.Ports.Length==8 && f.rowsPanel.VerticalScroll.Visible,"scroll to seventh");
                    f.Titles[7].Text="Recorder, <test>";
                    f.Ports[7].Value=55360;
                    f.Routes[7].Checked=true;
                    using(var sink=Listener(55360))
                    {
                        f.action.PerformClick();
                        Check(f.Current!=null,"seven outputs");
                        upstream.Send(sample,sample.Length,dest);
                        Receive(xc,sample,55276); Receive(map,sample,55276); Receive(sink,sample,55276);
                    }
                    f.Close();
                }
                using(var f=Open())
                {
                    Check(f.Current!=null && f.sourceName.Text=="CoTASA & simulator" && f.Titles[7].Text=="Recorder, <test>" &&
                        f.Titles[6].Text=="CoTASA" && f.Ports[6].Value==55277 && !f.Routes[6].Checked,"source and restoration persisted");
                    f.Commands.Items[0].PerformClick();
                    f.action.PerformClick();
                    while(f.RemoveButtons.Count>0) f.RemoveButtons[0].PerformClick();
                    f.action.PerformClick();
                    Check(f.Current==null,"empty rejected");
                    Choose(f,"Restore CoMoMap");
                    f.Routes[1].Checked=true;
                    f.action.PerformClick();
                    Check(f.Current!=null && f.Ports[1].Value==55279,"restore after empty");
                    f.Close();
                }
                Check(File.ReadAllText(cfg)==legacy && File.ReadAllText(options)==prefs,"legacy files unchanged");
            }
            File.Delete(Saved);
            File.Delete(cfg);
            File.Delete(options);
            Console.WriteLine("PASS CoTASA 55277 to splitter 55276 to XCSoar 55278 and CoMoMap 55279, exact payload, source and legacy files preserved, remove, restart, restore, seven routes, empty list recovery");
        }

        static void Network()
        {
            File.Delete(Saved);
            File.WriteAllText(cfg,"55277,55278,True,55279,True,55280,True,55281,False,55282,False,55283,False");
            using (var xc = Listener(55278))
            using (var tas = Listener(55279))
            using (var absent = Listener(55281))
            using (var other = Listener())
            using (var send = Listener())
            using (var f = Open())
            {
                Check(f.Current != null && f.State == "Waiting" && f.Tray.Visible, "initial state " + f.warning.Text);
                CheckDpi(f.Handle);
                Check(f.input.Text == "Incoming UDP port" && f.port0.Value==55277 && f.port0.AccessibleName=="Incoming UDP port", "source label");
                Check(f.action.Text=="Stop / Edit" && f.Commands.Items[2].Text==f.action.Text,"running caption");
                Console.WriteLine("PASS incoming port label, Stop / Edit and per-monitor V2 at " + f.DeviceDpi + " DPI");
                var amber = f.Tray.Icon;
                UdpClient map = Listener(55280);
                try
                {
                    var rng = new Random(7);
                    var dest = new IPEndPoint(local,55277);
                    var sw = Stopwatch.StartNew();
                    for (int i = 1; i <= 250; ++i)
                    {
                        if (i == 51) map.Close();
                        if (i == 151) map = Listener(55280);
                        byte[] bytes = new byte[i == 8 ? 65507 : i == 10 ? 0 : 432];
                        rng.NextBytes(bytes);
                        send.Send(bytes, bytes.Length, dest);
                        Receive(xc, bytes, 55277);
                        Receive(tas, bytes, 55277);
                        if (i <= 50 || i > 150) Receive(map, bytes, 55277);
                        while (sw.ElapsedMilliseconds < i * 20) Wait(3);
                    }
                    Until(()=>f.Tray.Text.Contains("250 packets"),"one-second tooltip refresh",2500);
                    Check(f.State == "Receiving" && f.Tray.Icon != amber && f.Tray.Text.Contains("250 packets") && f.Tray.Text.Contains("Hz"), f.Tray.Text);
                    Check(double.Parse(f.rate.Text.Split(' ')[0]) > 0,"live Hz");
                    Check(other.Available == 0 && absent.Available == 0 && f.Current.Counts[4] == 0,"unrelated or disabled output");
                    Check(f.Current.Errors.All(x => x == 0), "UDP errors");
                    Picture(f, "Running");
                    Console.WriteLine("PASS 250/250 packets XCSoar and CoTASA, 150/150 CoMoMap across restart, 0 to 65507 bytes, source, rate and tooltip");
                    Until(() => f.State == "Waiting", "stale");
                    Check(f.Tray.Icon == amber && f.Current != null, "pause kept listener");
                    byte[] b = { 77 };
                    send.Send(b, 1, dest);
                    Receive(xc,b,55277);
                    Until(() => f.State == "Receiving","recovery");
                    f.Commands.Items[2].PerformClick();
                    Check(f.Current == null && f.State == "Stopped" && f.Tray.Icon != amber && !f.Commands.Items[2].Enabled,"stop");
                    Check(f.action.Text=="Save / Start" && f.Commands.Items[1].Text==f.action.Text,"editing caption");
                    f.Ports[1].Value = 55277;
                    f.action.PerformClick();
                    Check(f.State == "Fault" && f.Current == null && f.warning.Text.Contains("different"), "loop");
                    f.Ports[1].Value = 55279;
                    f.action.PerformClick();
                    Check(f.Current == null, "duplicate");
                    for (int i=1;i<=6;i++) f.Routes[i].Checked=false;
                    f.action.PerformClick();
                    Check(f.Current == null && f.warning.Text.Contains("at least"), "all disabled");
                    Console.WriteLine("PASS pause/resume, tray stop, input loop, duplicate output, all disabled");
                    var receivers = new UdpClient[7];
                    try
                    {
                        for (int i=0;i<=6;i++)
                        {
                            Check(f.Ports[i].Enabled,"port edit");
                            f.Ports[i].Value=55310+i;
                            if (i==0) continue;
                            receivers[i]=Listener(55310+i);
                            f.Routes[i].Checked=true;
                            Check(!f.Titles[i].ReadOnly,"title edit");
                            f.Titles[i].Text="Route, & \u03a9 " + i;
                        }
                        Check(f.State=="Stopped" && f.warning.Text.Length==0,"clear resolved input warning"); Picture(f,"Editing");
                        f.Commands.Items[1].PerformClick();
                        Check(f.Current != null && !f.Commands.Items[1].Enabled,"tray start");
                        for (int n=1;n<=100;n++)
                        {
                            if(n==21) receivers[4].Close();
                            if(n==81) receivers[4]=Listener(55314);
                            byte[] packet = {(byte)n};
                            send.Send(packet,1,new IPEndPoint(local,55310));
                            for(int i=1;i<=6;i++)
                                if(i!=4 || n<=20 || n>80) Receive(receivers[i],packet,55310);
                        }
                        Check(xc.Available == 0,"old port");
                        f.action.PerformClick();
                        f.Routes[1].Checked=false;
                        f.Titles[6].Text=" ";
                        f.action.PerformClick();
                        f.Close();
                        using (var restored=Open())
                        {
                            Check(restored.Current != null && !restored.Routes[1].Checked && restored.Titles[6].Text=="Extra 2","restore");
                            for(int i=0;i<=6;i++)
                            {
                                Check(restored.Ports[i].Value==55310+i,"saved port");
                                if(i>0 && i<6) Check(restored.Titles[i].Text=="Route, & \u03a9 "+i,"saved name");
                            }
                            send.Send(b,1,new IPEndPoint(local,55310));
                            for(int i=2;i<=6;i++) Receive(receivers[i],b,55310);
                            Check(receivers[1].Available==0,"disabled XCSoar");
                            restored.Close();
                        }
                    }
                    finally { foreach(var u in receivers) u?.Close(); }
                    Console.WriteLine("PASS six custom destinations, FFB absent 60/100, Unicode and punctuation, blank reset, disabled route, restart");
                }
                finally { map.Close(); }
            }
        }

        static void Options()
        {
            File.Delete(Saved);
            File.WriteAllText(cfg,"55276,55322,55323");
            using(var f=Open())
                Check(f.Ports[1].Value==55278 && f.Ports[2].Value==55322 && f.Ports[3].Value==55323,"v1.0");
            File.Delete(Saved);
            File.WriteAllText(cfg,"55276,55278,True,55279,False,55280,True,55281,False,55282,False,55283,False");
            using(var f=Open())
            {
                Check(!f.Routes[2].Checked && f.port0.Value==55276 && f.Visible,"v1.1");
                f.startHidden.Checked=true;
                f.exitWithSim.Checked=true;
                f.Close();
            }
            using(var f=Open())
            {
                Wait(1500);
                Check(!f.Visible && f.Tray.Visible && f.exitWithSim.Checked && f.Current!=null,"hidden, waiting before simulator");
                f.Commands.Items[0].PerformClick();
                Check(f.Visible && f.ShowInTaskbar,"tray open");
                f.WindowState=FormWindowState.Minimized;
                Wait(100);
                Check(f.Visible && f.ShowInTaskbar && f.WindowState==FormWindowState.Minimized,"normal minimise");
                f.Commands.Items[0].PerformClick();
                f.startHidden.Checked=false;
                f.exitWithSim.Checked=false;
                f.Commands.Items.Cast<ToolStripItem>().Single(i=>i.Text=="Exit").PerformClick();
                Check(f.IsDisposed,"tray exit");
            }
            using (var check=Open())
            {
                Check(check.Visible && !check.startHidden.Checked && !check.exitWithSim.Checked,"options saved off");
                Check(check.Text.EndsWith("1.5.3"), "caption");
                check.Close();
            }
            using(var busy=Listener(55276))
            using(var f=Open(true))
            {
                Check(f.warning.Visible && !f.info.Visible && f.warning.Left>=f.addOutput.Right,"input error visible");
                Check(f.Visible && f.ShowInTaskbar && f.Opacity==1 && f.State=="Fault" && f.Current==null,"busy input hidden");
                busy.Close();
                f.action.PerformClick();
                Check(f.Current!=null,"retry");
            }
            File.Delete(Saved);
            File.WriteAllText(cfg,"invalid");
            using(var f=Open(true)) Check(f.Visible && f.Current==null && f.warning.Text.Contains("Ports.txt"),"invalid settings");
            File.Delete(cfg);
            Console.WriteLine("PASS legacy formats, tray Open/Exit, saved launch preferences, minimise, busy input shown and retried, invalid settings");
        }

        static Process Launch(string exe,string args="")
        {
            return Process.Start(new ProcessStartInfo(exe,args) { WorkingDirectory=folder, UseShellExecute=false, CreateNoWindow=true });
        }

        static void Lifetime()
        {
            string name="TestSim"+Guid.NewGuid().ToString("N").Substring(0,8);
            string fake=Path.Combine(folder,name+".exe");
            File.Copy(Application.ExecutablePath,fake);
            File.WriteAllLines(options,new[]{"True","True"});
            using(var f=Open(false,name))
            {
                Wait(1500);
                Check(!f.IsDisposed && f.Searching && !f.Watching,"premature close or missing search");
                using(var sim=Launch(fake,"--standin"))
                {
                    Until(()=>f.Watching && !f.Searching,"attach and stop polling");
                    Check(!f.IsDisposed,"live process");
                    Until(()=>sim.HasExited,"sim exit");
                    Until(()=>f.IsDisposed,"late simulator auto exit");
                }
            }
            using(var sim=Launch(fake,"--standin"))
            using(var f=Open(false,name))
            {
                Check(f.Watching && !f.Searching,"attach existing process");
                f.Commands.Items[2].PerformClick();
                Until(()=>sim.HasExited,"sim exit");
                Until(()=>f.IsDisposed,"early simulator auto exit while stopped");
            }
            using(var sim=Launch(fake,"--standin"))
            using(var f=Open(false,name))
            {
                Check(f.Watching,"watch enabled");
                f.exitWithSim.Checked=false;
                Check(!f.Watching && !f.Searching,"cancel polling and event");
                Until(()=>sim.HasExited,"sim exit");
                Wait(1600);
                Check(!f.IsDisposed && f.Current!=null,"opt out");
                f.Close();
            }
            File.WriteAllLines(options,new[]{"True","True"});
            using(var first=Launch(fake,"--standin"))
            using(var f=Open(false,name))
            {
                Check(f.Watching,"initial watch");
                Until(()=>first.HasExited,"first exit");
                using(var next=Launch(fake,"--standin"))
                {
                    Until(()=>f.Watching && !f.Searching && !f.IsDisposed,"switch to replacement");
                    Wait(1500);
                    Check(!f.IsDisposed,"replacement still alive");
                    Until(()=>next.HasExited,"replacement exit");
                    Until(()=>f.IsDisposed,"replacement auto exit");
                }
            }
            Console.WriteLine("PASS attach without polling, detach, recheck after process replacement");
            Console.WriteLine("PASS process before/after launch, no UDP needed, exit while stopped, opt-out");
        }

        static void HiddenStats()
        {
            File.WriteAllLines(options,new[]{"True","False"});
            File.Delete(Saved);
            File.WriteAllText(cfg,"55330,55331,True,55332,False,55333,False,55334,False,55335,False,55336,False");
            using(var recv=Listener(55331))
            using(var send=Listener())
            using(var f=Open())
            {
                Check(!f.Visible && !f.Searching && !f.Watching,"no background monitor");
                var dest=new IPEndPoint(local,55330);
                for(int i=1;i<=36;i++)
                {
                    byte[] b={(byte)i};
                    send.Send(b,1,dest);
                    Receive(recv,b,55330);
                    Wait(60);
                }
                Until(()=>f.Tray.Text.Contains("36 packets"),"hidden tooltip");
                Check(f.count0.Text=="0" && f.counts[1].Text=="0","hidden controls stayed idle");
                f.Commands.Items[0].PerformClick();
                Check(f.Visible && f.count0.Text=="36" && f.counts[1].Text=="36" && double.Parse(f.Hz[1].Text)>0,"immediate restore");
                f.Commands.Items[3].PerformClick();
                Wait(100);
                f.Commands.Items[2].PerformClick();
                f.Commands.Items[1].PerformClick();
                Check(!f.Visible && f.Current!=null && f.Commands.Items[2].Enabled && !f.Commands.Items[1].Enabled,"hidden restart");
                send.Send(new byte[]{77},1,dest);
                Receive(recv,new byte[]{77},55330);
                Until(()=>f.State=="Receiving" && f.Tray.Text.Contains("1 packets"),"hidden restart state");
                Until(()=>f.State=="Waiting","hidden pause");
                f.Commands.Items[0].PerformClick();
                Check(f.count0.Text=="1" && double.Parse(f.Hz[1].Text)==0,"restored idle");
                f.Close();
            }
            Console.WriteLine("PASS hidden counters suspended, tray tooltip, immediate restore, tray restart, zero idle rate and no simulator polling when off");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        static void Layouts()
        {
            var primary = new Rectangle(0,0,3840,2070);
            var left = new Rectangle(-2560,-180,2560,1390);
            var right = new Rectangle(3840,200,1920,1030);
            var compact = new Rectangle(0,40,1280,680);
            var normal = new Size(1100,650);
            foreach (Rectangle work in new[]{left,primary,right,compact})
            foreach (int dpi in new[]{96,120,144,168,192,240})
            foreach (int x in new[]{-4900,-2500,-10,0,300,1600,3810,4020,8000})
            foreach (int y in new[]{-3000,-160,20,250,920,3000})
            {
                var window = new Rectangle(x,y,752*dpi/96,517*dpi/96);
                var fit = WindowPlacement.Fit(window,window.Size,work);
                Check(work.Contains(fit),"window outside work area");
                if (work.Contains(window)) Check(fit==window,"valid window moved");
                Check(WindowPlacement.Fit(fit,window.Size,work)==fit,"unstable placement");
            }
            foreach (var work in new[]{left,right})
            {
                Rectangle outer = new Rectangle(work.Left+50,work.Top+50,normal.Width,normal.Height);
                Check(WindowPlacement.Fit(outer,normal,work)==outer,"outer placement");
                var single = WindowPlacement.Fit(outer,normal,primary);
                Check(single.Location==new Point(1370,710),"centre on remaining primary");
                Check(WindowPlacement.Fit(single,normal,primary)==single,"return to three moved valid position");
            }
            Console.WriteLine("PASS 1296 placement cases across six DPI scales, negative origins, taskbar offsets, small screens and 3-to-1-to-3 transitions");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetWindowLongW(IntPtr hwnd,int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int SetWindowLongW(IntPtr hwnd,int index,int style);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint key,byte alpha,uint flags);
        const int Layered = 0x80000;
        static void Opaque(IntPtr hwnd)
        {
            Check(IsWindowVisible(hwnd) && !IsIconic(hwnd) &&
                (GetWindowLongW(hwnd,-20)&Layered)==0,"expected visible non-layered native window");
        }

        static IntPtr MakeInvisible(MainForm f)
        {
            // Reproduce the symptom independently of the managed Visible and Opacity flags.
            IntPtr hwnd=f.Handle;
            SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|Layered);
            Check(SetLayeredWindowAttributes(hwnd,0,0,2) && IsWindowVisible(hwnd) &&
                !IsIconic(hwnd) && f.Visible && f.Opacity==1,"failed to inject invisible window");
            return hwnd;
        }

        static void WindowRecovery()
        {
            File.Delete(Saved);
            File.WriteAllLines(options,new[]{"False","False"});
            File.WriteAllText(cfg,"55330,55331,True,55332,False,55333,False,55334,False,55335,False,55336,False");
            using(var recv=Listener(55331))
            using(var send=Listener())
            using(var f=Open())
            {
                var dest=new IPEndPoint(local,55330);
                var outside=new Point(SystemInformation.VirtualScreen.Right+1700,200);
                var original=f.Bounds;
                var relay=f.Current;
                var settings=File.ReadAllBytes(Saved);
                var prefs=File.ReadAllBytes(options);
                Check(WindowPlacement.WorkingArea(f.Bounds).Contains(f.Bounds),"startup placement");
                Action notify=()=>SendMessage(f.Handle,0x007e,(IntPtr)32,IntPtr.Zero);
                Action<int> packet=n=>{
                    var b=BitConverter.GetBytes(n);
                    send.Send(b,b.Length,dest);
                    Receive(recv,b,55330);
                    Check(f.Current==relay,"relay restarted");
                };
                Opaque(f.Handle);
                var stale=MakeInvisible(f);
                notify(); Wait(100);
                Check(stale!=f.Handle,"stale display handle");
                Opaque(f.Handle);
                stale=MakeInvisible(f);
                f.Commands.Items[0].PerformClick();
                Wait(100);
                Check(stale!=f.Handle,"stale Open handle");
                Opaque(f.Handle);
                CheckDpi(f.Handle);
                Console.WriteLine("PASS zero-alpha native window recovered by display change and tray Open");
                Check(f.Bounds==original,"unnecessary move on display notification");
                f.Location=outside;
                Check(!SystemInformation.VirtualScreen.IntersectsWith(f.Bounds),"test setup off screen");
                for(int i=0;i<6;i++) notify();
                Until(()=>WindowPlacement.WorkingArea(f.Bounds).Contains(f.Bounds),"off-screen display recovery");
                packet(1);
                f.Location=outside;
                f.Commands.Items[0].PerformClick();
                Wait(100);
                Check(WindowPlacement.WorkingArea(f.Bounds).Contains(f.Bounds),"open while visible and off-screen");
                for(int i=0;i<3;i++)
                {
                    SendMessage(f.Handle,0x0112,(IntPtr)0xF020,IntPtr.Zero);
                    Wait(120);
                    Check(f.WindowState==FormWindowState.Minimized && f.Visible && f.ShowInTaskbar,"taskbar minimise");
                    notify();
                    Wait(100);
                    Check(f.WindowState==FormWindowState.Minimized,"unwanted restore");
                    packet(2+i);
                    stale=f.Handle;
                    SendMessage(f.Handle,0x0112,(IntPtr)0xF120,IntPtr.Zero);
                    Wait(150);
                    Check(stale!=f.Handle,"pending rebuild after taskbar restore");
                    Opaque(f.Handle);
                    Check(f.WindowState==FormWindowState.Normal && f.Visible &&
                        WindowPlacement.WorkingArea(f.Bounds).Contains(f.Bounds),"taskbar restore");
                }
                f.WindowState=FormWindowState.Minimized;
                Wait(100);
                var before=f.count0.Text;
                packet(5);
                Wait(1300);
                Check(f.count0.Text==before && f.Tray.Text.Contains("5 packets"),"taskbar counters suspended");
                f.Commands.Items[0].PerformClick();
                Check(f.count0.Text=="5" && f.Visible,"refresh after taskbar restore");
                f.Location=outside;
                f.Commands.Items[3].PerformClick();
                notify();
                Wait(150);
                Check(!f.Visible && !f.IsDisposed,"tray stays hidden");
                packet(6);
                f.Commands.Items[0].PerformClick();
                Wait(150);
                Check(f.Visible && f.ShowInTaskbar && f.count0.Text=="6" &&
                    WindowPlacement.WorkingArea(f.Bounds).Contains(f.Bounds),"tray recovery");
                Opaque(f.Handle);
                f.action.PerformClick();
                f.sourceName.Text="Unsaved edit";
                MakeInvisible(f);
                notify(); Wait(150);
                Opaque(f.Handle);
                Check(f.sourceName.Text=="Unsaved edit" && f.Current==null,"edits lost");
                Check(settings.SequenceEqual(File.ReadAllBytes(Saved)) && prefs.SequenceEqual(File.ReadAllBytes(options)),"window operations changed settings");
                f.Close();
            }
            Console.WriteLine("PASS Windows display messages, actual off-screen recovery, repeated minimise and restore commands, explicit tray hide, idle controls, settings and uninterrupted UDP");
        }

        sealed class FakeGitHub : HttpMessageHandler
        {
            internal TaskCompletionSource<HttpResponseMessage> Pending = new TaskCompletionSource<HttpResponseMessage>();
            internal int Calls;
            internal string Url, Agent;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Url=request.RequestUri.AbsoluteUri;
                Agent=request.Headers.UserAgent.ToString();
                token.Register(()=>Pending.TrySetCanceled());
                Interlocked.Increment(ref Calls);
                return Pending.Task;
            }
        }

        static void Support()
        {
            File.Delete(Saved);
            File.WriteAllLines(options,new[]{"True","False"});
            File.WriteAllText(cfg,"55330,55331,True,55332,False,55333,False,55334,False,55335,False,55336,False");
            using(var recv=Listener(55331))
            using(var send=Listener())
            using(var f=Open())
            {
                const string site="https://github.com/JBlyth/Condor-UDP-Splitter";
                var relay=f.Current;
                var old=File.ReadAllBytes(Saved);
                var update=f.Commands.Items[5];
                var help=f.Commands.Items[6];
                Check(!f.Visible && update.Text=="Check for updates" && help.Text=="Help and support","tray entries");
                string url="",message="";
                bool yes=false;
                var fake=new FakeGitHub();
                f.NewHandler=()=>fake;
                f.Browse=u=>url=u;
                f.Prompt=(m,b)=>{message=m;return yes && b==MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.No;};
                help.PerformClick();
                Check(url==site+"#readme" && fake.Calls==0,"help link");
                bool main=false;
                Action<int,string,string> exercise=(status,json,expected)=>{
                    url=message="";
                    fake=new FakeGitHub();
                    if(main) ((IButtonControl)f.updateLink).PerformClick();
                    else update.PerformClick();
                    Until(()=>Volatile.Read(ref fake.Calls)==1,"request");
                    Check(!f.updateLink.Enabled && f.updateLink.Text==update.Text,"both commands busy");
                    Check(!update.Enabled && fake.Agent=="CondorSplitter/1.5.3" &&
                        fake.Url=="https://api.github.com/repos/JBlyth/Condor-UDP-Splitter/releases/latest","GitHub request");
                    update.PerformClick();
                    byte[] b={1,2,3};
                    send.Send(b,b.Length,new IPEndPoint(local,55330));
                    Receive(recv,b,55330);
                    fake.Pending.SetResult(new HttpResponseMessage((HttpStatusCode)status){Content=new StringContent(json)});
                    Until(()=>update.Enabled,"check did not finish");
                    Check(message.Contains(expected) && fake.Calls==1 && f.Visible==main && relay==f.Current && f.updateLink.Enabled && f.updateLink.Text==update.Text &&
                        update.Text=="Check for updates","response "+message);
                    Check(url==(yes ? site+"/releases/latest" : ""),"unexpected browser launch");
                };
                exercise(200,"{\"tag_name\":\"v1.5.3\"}","No newer");
                exercise(200,"{\"tag_name\":\"1.5.2\"}","No newer");
                exercise(200,"{\"tag_name\":\"v1.10.0\"}","1.10.0");
                main=true;
                f.Commands.Items[0].PerformClick();
                Wait(150);
                CheckLinks(f);
                url="";
                ((IButtonControl)f.helpLink).PerformClick();
                Check(url==site+"#readme" && f.helpLink.Text==help.Text,"main help");
                yes=true;
                exercise(200,"{\"tag_name\":\"v1.5.4\",\"html_url\":\"https://invalid.invalid\"}","1.5.4");
                yes=false;
                exercise(404,"{}","No public release");
                exercise(403,"{}","Could not check");
                exercise(200,"broken","Could not check");
                exercise(200,"{\"tag_name\":\"v2.0.0\",\"prerelease\":true}","Could not check");
                Console.WriteLine("PASS main links and tray commands, layout, shared busy state and recovery");
                f.Commands.Items[3].PerformClick();
                fake=new FakeGitHub();
                update.PerformClick();
                Until(()=>update.Enabled && fake.Pending.Task.IsCanceled,"timeout",13000);
                Check(old.SequenceEqual(File.ReadAllBytes(Saved)),"settings modified");
                f.Browse=u=>{throw new InvalidOperationException();};
                help.PerformClick();
                Check(message.Contains("Readme.txt"),"browser failure");
                fake=new FakeGitHub();
                message="";
                update.PerformClick();
                Until(()=>Volatile.Read(ref fake.Calls)==1,"request before exit");
                f.Close(); Wait(200);
                Check(fake.Pending.Task.IsCanceled && message=="","cancel on close");
            }
            Console.WriteLine("PASS offline GitHub responses, version ordering, consent, fixed links, failure, timeout, cancel on exit, hidden relay and settings");
        }

        static void Standalone()
        {
            File.WriteAllLines(options,new[]{"False","False"});
            File.Delete(Saved);
            File.WriteAllText(cfg,"55330,55331,True,55332,False,55333,False,55334,False,55335,False,55336,False");
            string exe=Path.Combine(folder,"CondorSplitter.exe");
            File.Copy(typeof(MainForm).Assembly.Location,exe);
            File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Tests.exe.config"),exe+".config");
            using(var recv=Listener(55331))
            using(var send=Listener())
            using(var app=Launch(exe,"/minimized"))
            {
                try
                {
                    var dest=new IPEndPoint(local,55330);
                    byte[] b={42};
                    Until(()=>{send.Send(b,1,dest); return recv.Available>0;},"standalone forwarding",10000);
                    Receive(recv,b,55330);
                    Wait(350);
                    app.Refresh();
                    Check(!app.HasExited && app.MainWindowHandle==IntPtr.Zero,"switch did not hide");
                    using(var duplicate=Launch(exe))
                        Check(duplicate.WaitForExit(5000) && duplicate.ExitCode==0,"second copy");
                    Until(()=>{app.Refresh();return app.MainWindowHandle!=IntPtr.Zero;},"restore original");
                    Wait(200); app.Refresh(); Opaque(app.MainWindowHandle);
                    CheckDpi(app.MainWindowHandle);
                    Console.WriteLine("PASS standalone window reports per-monitor V2");
                    Check(app.MainWindowTitle.Contains("1.5.3"),"version");
                    Check(File.ReadAllLines(options)[0]=="False","switch persisted");
                    Check(app.CloseMainWindow() && app.WaitForExit(5000) && app.ExitCode==0,"close");
                }
                finally { if(!app.HasExited) app.Kill(); }
            }
            using(var released=Listener(55330)) Console.WriteLine("PASS standalone EXE /minimized, live forwarding, duplicate restores first instance, version, clean release");
        }

        [STAThread]
        static int Main(string[] args)
        {
            if(args.Contains("--standin")) { Thread.Sleep(3400); return 0; }
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                folder=Directory.CreateDirectory(Path.Combine(Application.StartupPath,"Run-"+Guid.NewGuid().ToString("N"))).FullName;
                Console.WriteLine(folder);
                cfg=Path.Combine(folder,"Ports.txt");
                options=Path.Combine(folder,"Startup.txt");
                Layouts();
                Clocks();
                Routing();
                Rates();
                Network();
                Options();
                Lifetime();
                HiddenStats();
                WindowRecovery();
                Support();
                Standalone();
                Console.WriteLine("ALL CHECKS PASSED");
                return 0;
            }
            catch(Exception ex) {Console.Error.WriteLine(ex); return 1;}
        }
    }
}








