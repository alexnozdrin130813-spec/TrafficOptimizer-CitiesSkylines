using System;
using ICities;
using TrafficOptimizer.Core;
using TrafficOptimizer.Services;

namespace TrafficOptimizer
{
    /// <summary>
    /// Отвечает за загрузку и выгрузку игровых уровней.
    /// </summary>
    public sealed class LoadingExtension :
        LoadingExtensionBase
    {

        /// <summary>
        /// Вызывается после загрузки карты/города.
        /// </summary>
        public override void OnLevelLoaded(
            LoadMode mode)
        {
            base.OnLevelLoaded(mode);


            Logger.Info(
                "Level loaded. Mode: " + mode + "");


            GameState.CityLoaded = true;
            GameState.CityLoadedTime = DateTime.Now;
            JunctionConnectionService.OnCityLoaded();


            Logger.Info(
                "City state activated.");
        }



        /// <summary>
        /// Вызывается перед выгрузкой города.
        /// </summary>
        public override void OnLevelUnloading()
        {
            Logger.Info(
                "Level unloading...");


            GameState.CityLoaded = false;
            GameState.CityLoadedTime = DateTime.MinValue;
            JunctionConnectionService.OnCityUnloading();


            base.OnLevelUnloading();
        }



        /// <summary>
        /// Вызывается при полной выгрузке мода.
        /// </summary>
        public override void OnReleased()
        {
            Logger.Info(
                "LoadingExtension released.");


            base.OnReleased();
        }
    }
}
