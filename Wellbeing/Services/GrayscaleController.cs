using System.Runtime.InteropServices;

namespace Wellbeing.Services
{
    public sealed class GrayscaleController : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MagColorEffect
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 25)]
            public float[] Transform;
        }

        [DllImport("Magnification.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MagInitialize();

        [DllImport("Magnification.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MagUninitialize();

        [DllImport("Magnification.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MagSetFullscreenColorEffect(ref MagColorEffect pEffect);

        private static readonly float[] GrayscaleMatrix =
        {
            0.2126f, 0.2126f, 0.2126f, 0.0f, 0.0f,
            0.7152f, 0.7152f, 0.7152f, 0.0f, 0.0f,
            0.0722f, 0.0722f, 0.0722f, 0.0f, 0.0f,
            0.0f,    0.0f,    0.0f,    1.0f, 0.0f,
            0.0f,    0.0f,    0.0f,    0.0f, 1.0f
        };

        private static readonly float[] IdentityMatrix =
        {
            1.0f, 0.0f, 0.0f, 0.0f, 0.0f,
            0.0f, 1.0f, 0.0f, 0.0f, 0.0f,
            0.0f, 0.0f, 1.0f, 0.0f, 0.0f,
            0.0f, 0.0f, 0.0f, 1.0f, 0.0f,
            0.0f, 0.0f, 0.0f, 0.0f, 1.0f
        };

        private bool _initialized;
        private bool _disposed;

        public bool IsActive { get; private set; }
        public string? LastError { get; private set; }

        public bool Enable()
        {
            if (_disposed) return false;
            if (IsActive) return true;

            try
            {
                if (!_initialized)
                {
                    if (!MagInitialize())
                    {
                        LastError = $"Magnification API の初期化に失敗しました (エラーコード: {Marshal.GetLastWin32Error()})。";
                        return false;
                    }
                    _initialized = true;
                }

                var effect = new MagColorEffect { Transform = (float[])GrayscaleMatrix.Clone() };
                if (!MagSetFullscreenColorEffect(ref effect))
                {
                    LastError = $"グレースケールの適用に失敗しました (エラーコード: {Marshal.GetLastWin32Error()})。";
                    return false;
                }

                IsActive = true;
                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
            {
                LastError = $"この環境ではグレースケールAPIを利用できません: {ex.Message}";
                return false;
            }
        }

        public bool Disable()
        {
            if (!IsActive && !_initialized) return true;

            try
            {
                if (_initialized)
                {
                    var identity = new MagColorEffect { Transform = (float[])IdentityMatrix.Clone() };
                    MagSetFullscreenColorEffect(ref identity);
                    MagUninitialize();
                    _initialized = false;
                }

                IsActive = false;
                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
            {
                IsActive = false;
                _initialized = false;
                LastError = ex.Message;
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            Disable();
            _disposed = true;
        }
    }
}
