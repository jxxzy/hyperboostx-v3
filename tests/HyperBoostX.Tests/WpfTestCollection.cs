using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace HyperBoostX.Tests;

/// <summary>
/// Single-instance WPF STA Dispatcher fixture shared across all WPF render, DPI, and accessibility
/// tests so System.Windows.Application is created at most once per AppDomain and never races in parallel.
/// </summary>
public sealed class WpfApplicationFixture : IDisposable
{
    private readonly Thread _staThread;
    private readonly ManualResetEventSlim _ready = new(false);
    private Dispatcher? _dispatcher;
    private HyperBoostX.App.App? _app;
    private Exception? _startupError;

    public WpfApplicationFixture()
    {
        _staThread = new Thread(() =>
        {
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                if (System.Windows.Application.Current is HyperBoostX.App.App existing)
                {
                    _app = existing;
                }
                else if (System.Windows.Application.Current is null)
                {
                    _app = new HyperBoostX.App.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    _app.InitializeComponent();
                }
            }
            catch (Exception ex)
            {
                _startupError = ex;
            }
            finally
            {
                _ready.Set();
            }

            if (_startupError is null)
                Dispatcher.Run();
        });
        _staThread.SetApartmentState(ApartmentState.STA);
        _staThread.IsBackground = true;
        _staThread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(30)))
            throw new TimeoutException("Timed out initializing shared WPF STA fixture.");
        if (_startupError is not null)
            ExceptionDispatchInfo.Capture(_startupError).Throw();
    }

    public void Invoke(Action action, TimeSpan timeout)
    {
        if (_dispatcher is null)
            throw new InvalidOperationException("Shared WPF STA dispatcher is not initialized.");

        Exception? captured = null;
        var completed = new ManualResetEventSlim(false);
        _dispatcher.BeginInvoke(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
            finally { completed.Set(); }
        });

        if (!completed.Wait(timeout))
            throw new TimeoutException($"WPF STA test operation timed out after {timeout.TotalSeconds:F0}s.");
        if (captured is not null)
            ExceptionDispatchInfo.Capture(captured).Throw();
    }

    public void Dispose()
    {
        if (_dispatcher is not null && !_dispatcher.HasShutdownStarted)
        {
            try
            {
                var done = new ManualResetEventSlim(false);
                _dispatcher.BeginInvoke(() =>
                {
                    try { _app?.Shutdown(); } catch { }
                    finally { done.Set(); }
                });
                done.Wait(TimeSpan.FromSeconds(5));
                _dispatcher.InvokeShutdown();
                done.Dispose();
            }
            catch { }
        }
        _staThread.Join(TimeSpan.FromSeconds(5));
        _ready.Dispose();
    }
}

[CollectionDefinition("WpfSta", DisableParallelization = true)]
public sealed class WpfStaCollection : ICollectionFixture<WpfApplicationFixture>;
