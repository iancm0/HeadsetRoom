// "Iniciar com o Windows": cria/apaga o atalho HeadsetRoom.lnk na pasta Inicializar do usuario,
// apontando para este exe. Usa COM (IShellLinkW) direto, sem dependencias.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace HeadsetRoom
{
    public static class InicioComWindows
    {
        const string NomeAtalho = "HeadsetRoom.lnk";

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class CShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            [PreserveSig] int GetIDList(out IntPtr ppidl);
            [PreserveSig] int SetIDList(IntPtr pidl);
            [PreserveSig] int GetDescription([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            [PreserveSig] int GetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            [PreserveSig] int GetArguments([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            [PreserveSig] int GetHotkey(out short pwHotkey);
            [PreserveSig] int SetHotkey(short wHotkey);
            [PreserveSig] int GetShowCmd(out int piShowCmd);
            [PreserveSig] int SetShowCmd(int iShowCmd);
            [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            [PreserveSig] int Resolve(IntPtr hwnd, uint fFlags);
            [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static string CaminhoAtalho()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), NomeAtalho);
        }

        static string CaminhoExe()
        {
            string p = Environment.ProcessPath;
            return string.IsNullOrEmpty(p) ? null : Path.GetFullPath(p);
        }

        // true se o atalho existe E aponta para este exe
        public static bool Ativo()
        {
            try
            {
                string lnk = CaminhoAtalho();
                string exe = CaminhoExe();
                if (exe == null || !File.Exists(lnk)) return false;
                object o = new CShellLink();
                try
                {
                    ((IPersistFile)o).Load(lnk, 0);
                    StringBuilder sb = new StringBuilder(520);
                    int hr = ((IShellLinkW)o).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                    if (hr < 0) return false;
                    string alvo = sb.ToString();
                    if (alvo.Length == 0) return false;
                    return string.Equals(Path.GetFullPath(alvo), exe, StringComparison.OrdinalIgnoreCase);
                }
                finally { Marshal.FinalReleaseComObject(o); }
            }
            catch (Exception) { return false; }
        }

        public static void Ativar()
        {
            string exe = CaminhoExe();
            if (exe == null) throw new InvalidOperationException("nao sei o caminho deste executavel");
            string lnk = CaminhoAtalho();
            string dir = Path.GetDirectoryName(lnk);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            object o = new CShellLink();
            try
            {
                IShellLinkW l = (IShellLinkW)o;
                Checar(l.SetPath(exe));
                Checar(l.SetWorkingDirectory(Path.GetDirectoryName(exe)));
                Checar(l.SetDescription("HeadsetRoom - controle nao oficial para fones"));
                Checar(l.SetIconLocation(exe, 0));
                ((IPersistFile)o).Save(lnk, true);
            }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        public static void Desativar()
        {
            string lnk = CaminhoAtalho();
            if (File.Exists(lnk)) File.Delete(lnk);
        }

        static void Checar(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    }
}
