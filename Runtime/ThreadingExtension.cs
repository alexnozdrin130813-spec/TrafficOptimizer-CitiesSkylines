using ICities;
using TrafficOptimizer.Core;
using TrafficOptimizer.Services;

namespace TrafficOptimizer
{
    /// <summary>
    /// Главный игровой цикл TrafficOptimizer.
    /// Здесь НЕ должна находиться логика оптимизации.
    /// Он только передаёт управление сервисам.
    /// </summary>
    public sealed class ThreadingExtension :
        ThreadingExtensionBase
    {

        private ulong _lastFrame;
        private int _updateTick;


        /// <summary>
        /// Вызывается каждый игровой кадр.
        /// </summary>
        public override void OnUpdate(
            float realTimeDelta,
            float simulationTimeDelta)
        {
            base.OnUpdate(
                realTimeDelta,
                simulationTimeDelta);


            if (!GameState.CityLoaded)
                return;


            ulong frame =
                SimulationManager.instance.m_currentFrameIndex;


            GameState.UpdateFrame(frame);



            // Обновляем только если кадр изменился
            if (frame == _lastFrame)
                return;


            _lastFrame = frame;

            _updateTick++;
            if ((_updateTick % 64) != 0)
                return;

            UpdateSystems(frame);
        }



        /// <summary>
        /// Центральное обновление систем.
        /// Позже здесь появятся Services.
        /// </summary>
        private void UpdateSystems(
            ulong frame)
        {
            ServiceManager.UpdateAll();

#if DEBUG
            if (frame % 256 == 0)
            {
                Logger.Debug(
                    "Simulation frame: " + frame + "");
            }
#endif
        }
    }
}
