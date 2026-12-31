using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Xml;

// A single invocation has no dependencies on a running consumer or on Codex storage.
internal static class CodexHook
{
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    const int InputLimit = 2 * 1024 * 1024;

    static void Main()
    {
        try {
            using (var deadline = new Timer(_ => Environment.Exit(0), null, 1500, Timeout.Infinite)) {
                var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (String.IsNullOrEmpty(local) || local.Length < 3 || local[1] != ':' || local[2] != '\\') return;
                var dir = Path.Combine(local, "PawPeek48", "codex");
                var gate = Path.Combine(dir, "enabled");
                var epoch = ReadEpoch(gate);
                if (epoch == null) return;
                var utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                var fields = ReadInput(Console.OpenStandardInput());
                if (fields == null) return;
                var desktop = DesktopIdentity.Check();
                var instance = Token(epoch, "instance", desktop ?? "unverified");
                var session = Token(epoch, "session", fields["session_id"]);
                var run = Token(epoch, "run", fields["turn_id"]);
                // Only validated hexadecimal values, constants and a UTC timestamp are emitted.
                var body = "{\"epoch\":\"" + epoch + "\",\"instance\":\"" + instance + "\",\"session\":\"" + session +
                    "\",\"run\":\"" + run + "\",\"event\":\"" + fields["hook_event_name"] + "\",\"utc\":\"" + utc +
                    "\",\"verified\":" + (desktop == null ? "false" : "true") + "}";
                var name = Path.Combine(dir, Guid.NewGuid().ToString("N"));
                using (var output = new FileStream(name + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    var bytes = Utf8.GetBytes(body);
                    output.Write(bytes, 0, bytes.Length);
                }
                try {
                    if (ReadEpoch(gate) == epoch) File.Move(name + ".tmp", name + ".json");
                } finally { File.Delete(name + ".tmp"); }
            }
        } catch { /* No diagnostics containing input, no hook decision or model context. */ }
    }

    static string Token(string epoch, string kind, string id)
    {
        using (var hash = SHA256.Create()) {
            var b = hash.ComputeHash(Utf8.GetBytes(epoch + "/" + kind + "/" + id));
            return BitConverter.ToString(b, 0, 16).Replace("-", "").ToLowerInvariant();
        }
    }

    static string ReadEpoch(string path)
    {
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) {
            if (file.Length > 40) return null;
            using (var r = new StreamReader(file, Utf8, true)) {
                var epoch = r.ReadToEnd().TrimEnd('\r', '\n');
                Guid value;
                if (epoch.Length != 32 || !Guid.TryParseExact(epoch, "N", out value)) return null;
                // Do not retain a producer-side handle between checks: its lifetime
                // must not keep a crashed consumer's event alive while reading stdin.
                using (var live = EventWaitHandle.OpenExisting(@"Local\PawPeek48-" + epoch,
                    System.Security.AccessControl.EventWaitHandleRights.Synchronize))
                    return live.WaitOne(0) ? epoch : null;
            }
        }
    }

    static Dictionary<string,string> ReadInput(Stream input)
    {
        var data = new byte[InputLimit + 1];
        int n = 0, got;
        while ((got = input.Read(data, n, data.Length - n)) > 0) {
            n += got;
            if (n > InputLimit) return null;
        }
        var fields = new Dictionary<string,string>(StringComparer.Ordinal);
        // Forward-only reader: never instantiate arbitrary input objects or follow paths.
        using (var r = JsonReaderWriterFactory.CreateJsonReader(data, 0, n, Utf8, new XmlDictionaryReaderQuotas(), null)) {
            if (!r.Read() || r.GetAttribute("type") != "object") return null;
            r.ReadStartElement();
            while (r.NodeType == XmlNodeType.Element) {
                var key = r.LocalName;
                switch (key) {
                    case "agent_id": case "agent_type":
                        if (r.GetAttribute("type") != "null" || fields.ContainsKey(key)) return null;
                        fields.Add(key, null); r.Skip(); break;
                    case "hook_event_name": case "session_id": case "turn_id":
                        if (r.GetAttribute("type") != "string" || fields.ContainsKey(key)) return null;
                        var value = r.ReadElementContentAsString();
                        if (String.IsNullOrWhiteSpace(value) || value.Length > 192) return null;
                        fields.Add(key, value); break;
                    default: r.Skip(); break;
                }
            }
            r.ReadEndElement();
            if (!r.EOF || !fields.ContainsKey("session_id") || !fields.ContainsKey("turn_id")) return null;
            switch (fields["hook_event_name"]) {
                case "UserPromptSubmit": case "PermissionRequest": case "Stop": case "Interrupt": return fields;
                default: return null;
            }
        }
    }
}

// No process enumeration, command-line inspection, memory reads or debug attachment.
internal static class DesktopIdentity
{
    const string Package = "OpenAI.Codex_26.1218.14179.0_x64__2p2nqsd0c76g0";
    [StructLayout(LayoutKind.Sequential)]
    struct Basic { public IntPtr Status, Peb, Affinity, Priority, Pid, Parent; }
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)] static extern int GetPackageFullName(IntPtr h, ref int size, StringBuilder name);
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int info, out Basic basic, int size, out int returned);

    static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
    internal static string Check()
    {
        try {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var root = Path.Combine(programs, "WindowsApps", Package, "app");
            var system = Environment.SystemDirectory;
            uint pid = GetCurrentProcessId();
            long latest = long.MaxValue;
            bool backend = false;
            for (int i=0; i<4 && pid!=0; i++) {
                var h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
                if (h == IntPtr.Zero) return null;
                try {
                    long birth, exit, kernel, user;
                    if (!GetProcessTimes(h, out birth, out exit, out kernel, out user) || exit != 0 || birth > latest) return null;
                    latest = birth;
                    Basic info; int size;
                    if (NtQueryInformationProcess(h, 0, out info, Marshal.SizeOf(typeof(Basic)), out size) != 0) return null;
                    pid = checked((uint)info.Parent.ToInt64());
                    if (i == 0) continue;
                    var buf = new StringBuilder(1024); size = buf.Capacity;
                    if (!QueryFullProcessImageName(h, 0, buf, ref size)) return null;
                    string image = buf.ToString();
                    if (i == 1 && (Same(image, Path.Combine(system,"cmd.exe")) ||
                        Same(image, Path.Combine(system,@"WindowsPowerShell\v1.0\powershell.exe")) ||
                        Same(image, Path.Combine(programs,@"PowerShell\7\pwsh.exe")))) continue;
                    size = buf.Capacity;
                    if (GetPackageFullName(h, ref size, buf) != 0 || !Same(buf.ToString(), Package)) return null;
                    if (backend) {
                        if (!Same(image, Path.Combine(root,"ChatGPT.exe"))) return null;
                        return Package + "/" + info.Pid.ToInt64() + "/" + birth;
                    }
                    if (!Same(image, Path.Combine(root,@"resources\codex.exe"))) return null;
                    backend = true;
                } finally { CloseHandle(h); }
            }
        } catch { }
        return null;
    }
}
