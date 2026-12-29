using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace FanControlLite
{
    // Protocol implemented by the public Lenovo-Fan-Control project.
    // Only the known automatic/high commands are used, never direct EC access.
    internal static class EnergyDriver
    {
        [DllImport("kernel32.dll", EntryPoint="CreateFileW", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern SafeFileHandle Open(string name, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle handle, uint code,
            byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);

        private static SafeFileHandle GetHandle(uint access)
        {
            SafeFileHandle handle = Open(@"\\.\EnergyDrv", access, 0, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error, "Não foi possível abrir EnergyDrv (Win32 " + error + ").");
            }
            return handle;
        }

        internal static uint ReadState()
        {
            using (SafeFileHandle handle = GetHandle(0x80000000U))
            {
                byte[] input = BitConverter.GetBytes(14U);
                byte[] output = new byte[4];
                uint returned;
                if (!DeviceIoControl(handle, 0x831020C4U, input, 4, output, 4, out returned, IntPtr.Zero))
                {
                    int error = Marshal.GetLastWin32Error();
                    throw new Win32Exception(error, "Leitura do estado rejeitada (Win32 " + error + ").");
                }
                if (returned != 4) throw new IOException("Estado incompleto: " + returned + " bytes.");
                return BitConverter.ToUInt32(output, 0);
            }
        }

        internal static void SetHigh(bool high)
        {
            using (SafeFileHandle handle = GetHandle(0x40000000U))
            {
                // Known Lenovo dust-removal start/stop request; no arbitrary register writes.
                uint[] values = new uint[] { 6U, 1U, high ? 1U : 0U };
                byte[] input = new byte[12];
                Buffer.BlockCopy(values, 0, input, 0, input.Length);
                uint returned;
                if (!DeviceIoControl(handle, 0x831020C0U, input, 12, null, 0, out returned, IntPtr.Zero))
                {
                    int error = Marshal.GetLastWin32Error();
                    throw new Win32Exception(error, "Comando rejeitado (Win32 " + error + ").");
                }
            }
        }
    }

    internal static class WindowsPowerMode
    {
        [DllImport("powrprof.dll", ExactSpelling=true)]
        private static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);
        [DllImport("powrprof.dll", ExactSpelling=true)]
        private static extern uint PowerSetUserConfiguredACPowerMode(ref Guid mode);

        internal static readonly Guid[] Modes = {
            new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"),
            Guid.Empty,
            new Guid("ded574b5-45a0-4f42-8737-46345c09c238")
        };
        internal static readonly string[] Names = { "Melhor eficiência", "Equilibrado", "Melhor desempenho" };
        internal static Guid Get()
        {
            Guid mode;
            uint result = PowerGetUserConfiguredACPowerMode(out mode);
            if (result != 0) throw new Win32Exception(unchecked((int)result), "Consulta do modo Windows falhou: " + result);
            return mode;
        }
        internal static string Describe(Guid mode)
        {
            int index = Array.IndexOf(Modes,mode);
            return index >= 0 ? Names[index] : "Modo não reconhecido (" + mode.ToString() + ")";
        }
        internal static void Apply(Guid mode)
        {
            if (Array.IndexOf(Modes,mode) < 0) throw new ArgumentException("Modo não suportado.");
            uint result = PowerSetUserConfiguredACPowerMode(ref mode);
            if (result != 0) throw new Win32Exception(unchecked((int)result), "Alteração do modo Windows falhou: " + result);
            if (Get() != mode) throw new InvalidOperationException("Alteração não confirmada pela leitura do Windows.");
        }
    }

    internal static class Compatibility
    {
        internal static string Verify()
        {
            string manufacturer = "", model = "", bios = "";
            var opts = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(8), ReturnImmediately = true };
            using (var search = new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"),
                new ObjectQuery("SELECT Manufacturer,Model FROM Win32_ComputerSystem"), opts))
            using (var rows = search.Get())
            {
                foreach (ManagementBaseObject row in rows)
                using (row)
                {
                    manufacturer = Convert.ToString(row["Manufacturer"]);
                    model = Convert.ToString(row["Model"]);
                    break;
                }
            }
            using (var search = new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"),
                new ObjectQuery("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"), opts))
            using (var rows = search.Get())
            {
                foreach (ManagementBaseObject row in rows)
                using (row) { bios = Convert.ToString(row["SMBIOSBIOSVersion"]); break; }
            }
            if (!String.Equals(manufacturer.Trim(), "LENOVO", StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(model.Trim(), "82VY", StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(bios.Trim(), "JKCN54WW", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Hardware fora do perfil testado: " + manufacturer + " / " + model + " / " + bios + ". Nenhum comando enviado.");
            return manufacturer + " " + model + " / BIOS " + bios;
        }

        internal static void CheckConflicts()
        {
            foreach (Process p in Process.GetProcesses())
            using (p)
            {
                string name;
                try { name = p.ProcessName.ToLowerInvariant(); }
                catch { continue; }
                if (name == "fancontrol" || (name == "fancontrollite02" || name == "fancontrollite03") || name.StartsWith("lenovofancontrol") ||
                    name.StartsWith("lenovofancurvegui") || name.StartsWith("nbfc") ||
                    name.StartsWith("notebookfancontrol"))
                    throw new InvalidOperationException("Feche o controlador concorrente: " + p.ProcessName + ".");
            }
        }
    }

}
