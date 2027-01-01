namespace CodeBoost.Logging
{

    public interface ILogger
    {
        /// <summary>
        /// Returns the settings to use for this logger.
        /// </summary>
        /// <returns>Settings to use for logger.</returns>
        LoggerSetting GetLoggerSetting();

        /// <summary>
        /// Disables always including stacktrace in development environments.
        /// </summary>
        /// <returns>True to disable always including stacktrace in development environments.</returns>
        /// <remarks>Even with unconditional inclusions disabled stacktrace will still be included for higher level log calls.</remarks>
        bool DisableUnconditionalDevelopmentStacktrace();

        /// <summary>
        /// Logs a message as information.
        /// </summary>
        void LogInformation(string message);

        /// <summary>
        /// Logs a message as warning.
        /// </summary>
        void LogWarning(string message);

        /// <summary>
        /// Logs a message as error.
        /// </summary>
        void LogError(string message);
    }
}
