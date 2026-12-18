using Orleans.Concurrency;
using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Grains
{
    public interface IGameRoomObserver : IGrainObserver
    {
        [OneWay]
        Task OnStateChangedAsync(string roomCode);
    }
}
