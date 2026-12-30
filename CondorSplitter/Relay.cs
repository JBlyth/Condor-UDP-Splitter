using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace CondorSplitter
{
    // Only a newly received datagram can trigger a send. Carry fractional
    // timing between arrivals, but never replay missed slots after a gap.
    internal sealed class OutputClock
    {
        private readonly long period;
        private long due;
        internal OutputClock(int milliseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            period = (Stopwatch.Frequency * milliseconds + 500) / 1000;
        }

        internal bool Take(long now)
        {
            if (period == 0) return true;
            if (now < due) return false;
            // Windows can deliver two successive datagrams almost together.
            // Preserve the original phase, retaining at most one due slot.
            // A long pause starts a fresh schedule with no catch-up.
            if (due == 0 || now - due >= Math.Max(period, Stopwatch.Frequency / 4))
                due = now + period;
            else
                due = Math.Max(now, due + period);
            return true;
        }
    }

    internal sealed class Relay : IDisposable
    {
        private readonly Socket socket;
        private readonly IPEndPoint[] targets;
        private readonly OutputClock[] clocks;
        private readonly Thread thread;
        private volatile bool stopping;
        internal readonly long[] Counts, Errors;
        internal long LastPacket;
        internal volatile string Fault;

        // A zero destination means the row is switched off.
        internal Relay(int[] ports, int[] intervals)
        {
            var used = new HashSet<int> { ports[0] };
            targets = new IPEndPoint[ports.Length];
            clocks = new OutputClock[ports.Length];
            Counts = new long[ports.Length];
            Errors = new long[ports.Length];
            for (int i = 1; i < ports.Length; i++)
            {
                if (ports[i] == 0) continue;
                if (!used.Add(ports[i]))
                    throw new ArgumentException("Use different ports for the input and each enabled output.");
                clocks[i] = new OutputClock(intervals[i]);
                targets[i] = new IPEndPoint(IPAddress.Loopback, ports[i]);
            }
            if (used.Count == 1) throw new ArgumentException("Enable at least one output.");
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                socket.ExclusiveAddressUse = true;
                socket.ReceiveBufferSize = 1024 * 1024;
                // Windows SIO_UDP_CONNRESET: closed receivers must not interrupt Receive.
                socket.IOControl(unchecked((int)0x9800000C), new byte[4], null);
                socket.Bind(new IPEndPoint(IPAddress.Loopback, ports[0]));
                thread = new Thread(Pump) { IsBackground = true, Name = "UDP relay" };
                thread.Start();
            }
            catch { socket.Dispose(); throw; }
        }

        private void Pump()
        {
            var buffer = new byte[65536];
            try
            {
                while (!stopping)
                {
                    int size = socket.Receive(buffer);
                    Interlocked.Increment(ref Counts[0]);
                    long now = Stopwatch.GetTimestamp();
                    Interlocked.Exchange(ref LastPacket, now);
                    for (int i = 1; i < targets.Length; i++)
                    {
                        if (targets[i] == null || !clocks[i].Take(now)) continue;
                        try
                        {
                            socket.SendTo(buffer, 0, size, SocketFlags.None, targets[i]);
                            Interlocked.Increment(ref Counts[i]);
                        }
                        catch (SocketException) { Interlocked.Increment(ref Errors[i]); }
                    }
                }
            }
            catch (Exception ex) { if (!stopping) Fault = ex.Message; }
        }

        public void Dispose()
        {
            stopping = true;
            socket.Close();
            thread.Join();
        }
    }
}
