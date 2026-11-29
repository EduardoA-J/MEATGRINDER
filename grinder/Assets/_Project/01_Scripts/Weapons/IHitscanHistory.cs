using System;

namespace Meatgrinder.Weapons
{
    // A host-supplied query scope restores all collider poses before damage is resolved.
    public interface IHitscanHistory
    {
        IDisposable BeginQuery();
    }
}
