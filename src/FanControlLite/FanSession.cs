using System;
using System.Threading;

namespace FanControlLite;

internal sealed class RestoreException(string message, Exception cause) : Exception(message,cause) { }

internal interface IFanIo
{
    uint State();
    void Set(bool high);
    void Settle(int ms);
}

internal sealed class FanSession(IFanIo io)
{
    // Values observed on the allowlisted 82VY / JKCN54WW.
    internal const uint FirmwareState = 133, HighState = 3;
    internal const long LeaseMs = 8000;
    internal bool OwnsCommand { get; private set; }
    internal long RenewAt { get; private set; } = long.MaxValue;

    internal void CheckIdle()
    {
        if (io.State() != FirmwareState)
            throw new InvalidOperationException("Estado inicial inesperado. Feche outros controles e use Restaurar ventilação.");
    }

    internal void RestoreKnown()
    {
        switch (io.State())
        {
            case HighState: Release(true); break;
            case FirmwareState: break;
            default: throw new InvalidOperationException("Estado de ventilação desconhecido. Confira o driver Lenovo.");
        }
    }

    internal void Update(bool wantHigh, long nowMs, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!wantHigh)
        {
            if (OwnsCommand) Release();
            return;
        }
        if (OwnsCommand && nowMs < RenewAt) return;
        if (OwnsCommand) Release();
        else CheckIdle();
        token.ThrowIfCancellationRequested();
        // Acquire before the write so a partially failed write also triggers cleanup.
        OwnsCommand = true;
        io.Set(true);
        io.Settle(450);
        if (io.State() != HighState)
            throw new InvalidOperationException("O driver não confirmou o modo alto.");
        RenewAt = nowMs + LeaseMs;
    }

    internal void Release(bool force = false)
    {
        if (!OwnsCommand && !force) return;
        Exception last = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                io.Set(false);
                io.Settle(30);
                if (io.State() != FirmwareState)
                {
                    io.Settle(200);
                    if (io.State() != FirmwareState)
                        throw new InvalidOperationException("Estado diferente da referência 133.");
                }
                OwnsCommand = false;
                RenewAt = long.MaxValue;
                return;
            }
            catch (Exception ex) { last = ex; }
        }
        throw new RestoreException("Retorno ao automático pendente. Use Restaurar ventilação. " + last?.Message, last);
    }
}
