using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace NillyShellAI
{
    // One immutable scope per process. A change of Hub account requires closing Shell first.
    internal static class AccountScope
    {
        private static string key = "guest-v2";
        internal static string Key { get { return key; } }
        internal static DateTime Expires = DateTime.MaxValue;
        internal static bool CanPersist { get { return SignedIn && DateTime.UtcNow < Expires; } }
        internal static bool SignedIn { get { return key!="guest-v2"; } }

        // Every running Shell holds one byte. A profile change must also hold all
        // other slots. Hub uses an exclusive file handle for its account dialog.
        private static readonly long Slot=System.Diagnostics.Process.GetCurrentProcess().Id;
        internal static bool Change(FileStream lease, Func<bool> show)
        {
            lease.Lock(0,Slot);
            try {
                lease.Lock(Slot+1,long.MaxValue-Slot-1);
                try { return show(); }
                finally { lease.Unlock(Slot+1,long.MaxValue-Slot-1); }
            } finally { lease.Unlock(0,Slot); }
        }

        internal static FileStream Open(string local,bool allowGuestFallback=false)
        {
            string root = Directory.CreateDirectory(Path.Combine(local, "NillyHub")).FullName;
            string file = Path.Combine(root, "account.dpapi");
            var lease = new FileStream(Path.Combine(root,"shell.lock"),FileMode.OpenOrCreate,FileAccess.Read,FileShare.Read);
            try
            {
                lease.Lock(Slot,1);
                key="guest-v2"; Expires=DateTime.MaxValue;
                if (!File.Exists(file)) return lease;
                if (new FileInfo(file).Length > 4096) throw new InvalidDataException();
                var raw = ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                string[] fields;
                try { fields = Encoding.ASCII.GetString(raw).Split('|'); }
                finally { Array.Clear(raw,0,raw.Length); }
                long ticks;
                if(fields.Length!=3 || !Regex.IsMatch(fields[0],@"\A[a-f0-9]{64}\z") ||
                   !Regex.IsMatch(fields[1],@"\A[a-f0-9]{64}\z") || !long.TryParse(fields[2],out ticks) ||
                   ticks<=DateTime.UtcNow.Ticks || ticks>DateTime.MaxValue.Ticks) throw new InvalidDataException();
                key = fields[1];
                Expires = new DateTime(ticks,DateTimeKind.Utc);
                return lease;
            }
            catch (Exception e) {
                if (allowGuestFallback && (e is InvalidDataException || e is CryptographicException)) {
                    key="guest-v2"; Expires=DateTime.MaxValue; return lease;
                }
                lease.Dispose(); throw;
            }
        }
    }
}
