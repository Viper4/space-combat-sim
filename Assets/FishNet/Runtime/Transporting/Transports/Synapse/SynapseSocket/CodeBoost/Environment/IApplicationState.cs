namespace CodeBoost.Environment
{

    public interface IApplicationState
    {
        /// <summary>
        /// Called when the application focus state changes.
        /// </summary>
        event FocusChangeEventHandler FocusChanged;

        delegate void FocusChangeEventHandler(bool isFocused);

        /// <summary>
        /// True if the application is quitting.
        /// </summary>
        bool IsQuitting();

        /// <summary>
        /// True if the application is playing.
        /// </summary>
        bool IsPlaying();

        /// <summary>
        /// Quits the application for editor or builds.
        /// </summary>
        void Quit();

        /// <summary>
        /// True if the application is being run within an editor, false if a build.
        /// </summary>
        bool IsEditor();

        /// <summary>
        /// True if the application is in development mode, false if release mode.
        /// </summary>
        /// <remarks>This should be true if running in the editor.</remarks>
        bool IsDevelopment();

        /// <summary>
        /// True if a GUI build, such as a client build.
        /// </summary>
        bool IsGuiBuild();

        /// <summary>
        /// True if a headless build, such as a server build.
        /// </summary>
        bool IsHeadlessBuild();
    }
}
