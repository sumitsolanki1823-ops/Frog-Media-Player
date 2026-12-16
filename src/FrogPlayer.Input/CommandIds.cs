namespace FrogPlayer.Input;

public static class CommandIds
{
    public const string OpenFile = "media.openFile";
    public const string OpenMultipleFiles = "media.openMultipleFiles";
    public const string OpenFolder = "media.openFolder";
    public const string OpenDisc = "media.openDisc";
    public const string OpenNetwork = "media.openNetwork";
    public const string OpenCapture = "media.openCapture";
    public const string OpenClipboard = "media.openClipboard";
    public const string SavePlaylist = "media.savePlaylist";
    public const string ConvertSave = "media.convertSave";
    public const string Quit = "app.quit";

    public const string JumpForward = "transport.jumpForward";
    public const string JumpBackward = "transport.jumpBackward";
    public const string JumpForward10 = "transport.jumpForward10";
    public const string JumpBackward10 = "transport.jumpBackward10";
    public const string JumpToTime = "transport.jumpToTime";
    public const string PlayPause = "transport.playPause";
    public const string Stop = "transport.stop";
    public const string Next = "playlist.next";
    public const string Previous = "playlist.previous";
    public const string NextFrame = "video.nextFrame";
    public const string Record = "playback.record";

    public const string IncreaseVolume = "audio.increaseVolume";
    public const string DecreaseVolume = "audio.decreaseVolume";
    public const string Mute = "audio.mute";
    public const string AudioDelayMinus = "audio.delayMinus";
    public const string AudioDelayPlus = "audio.delayPlus";

    public const string Fullscreen = "transport.fullscreen";
    public const string Snapshot = "video.snapshot";
    public const string SubtitleDelayMinus = "subtitle.delayMinus";
    public const string SubtitleDelayPlus = "subtitle.delayPlus";
    public const string Effects = "tools.effects";
    public const string MediaInformation = "tools.mediaInformation";
    public const string CodecInformation = "tools.codecInformation";
    public const string Messages = "tools.messages";
    public const string Preferences = "tools.preferences";
    public const string Playlist = "view.playlist";
    public const string MinimalInterface = "view.minimalInterface";
    public const string About = "help.about";
    public const string Shortcuts = "help.shortcuts";

    public const string ToggleSubtitles = "subtitle.toggle";
    public const string ToggleDeinterlace = "video.toggleDeinterlace";
    public const string CycleDeinterlace = "video.cycleDeinterlace";
    public const string CycleAspectRatio = "video.cycleAspectRatio";
    public const string CycleCrop = "video.cycleCrop";
    public const string CycleScale = "video.cycleScale";
    public const string CycleAudioTrack = "audio.cycleTrack";
    public const string CycleSubtitleTrack = "subtitle.cycleTrack";
    public const string CycleAudioDevice = "audio.cycleDevice";
    public const string Repeat = "playlist.repeat";
    public const string Shuffle = "playlist.shuffle";
    public const string ShowPosition = "transport.showPosition";
    public const string EscapeFullscreen = "transport.escapeFullscreen";
    public const string Slower = "transport.slower";
    public const string Faster = "transport.faster";
    public const string NormalSpeed = "transport.normalSpeed";
    public const string JumpLeft5 = "transport.jumpLeft5";
    public const string JumpRight5 = "transport.jumpRight5";
    public const string JumpLeft3 = "transport.jumpLeft3";
    public const string JumpRight3 = "transport.jumpRight3";
    public const string JumpLeft10 = "transport.jumpLeft10";
    public const string JumpRight10 = "transport.jumpRight10";
    public const string JumpLeft60 = "transport.jumpLeft60";
    public const string JumpRight60 = "transport.jumpRight60";
    public const string JumpLeft300 = "transport.jumpLeft300";
    public const string JumpRight300 = "transport.jumpRight300";
    public const string PreviousChapter = "video.previousChapter";
    public const string NextChapter = "video.nextChapter";
    public const string AddBookmark = "playback.addBookmark";
}

public static class PlayerCommandCatalog
{
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> DefaultGestures { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [CommandIds.OpenFile] = ["Ctrl+O"],
            [CommandIds.OpenMultipleFiles] = ["Ctrl+Shift+O"],
            [CommandIds.OpenFolder] = ["Ctrl+F"],
            [CommandIds.OpenDisc] = ["Ctrl+D"],
            [CommandIds.OpenNetwork] = ["Ctrl+N"],
            [CommandIds.OpenCapture] = ["Ctrl+C"],
            [CommandIds.OpenClipboard] = ["Ctrl+V"],
            [CommandIds.SavePlaylist] = ["Ctrl+S", "Ctrl+Y"],
            [CommandIds.ConvertSave] = ["Ctrl+R"],
            [CommandIds.Quit] = ["Ctrl+Q"],
            [CommandIds.PlayPause] = ["Space"],
            [CommandIds.Stop] = ["S"],
            [CommandIds.Next] = ["N"],
            [CommandIds.Previous] = ["P"],
            [CommandIds.NextFrame] = ["E"],
            [CommandIds.Record] = ["Shift+R"],
            [CommandIds.IncreaseVolume] = ["Up"],
            [CommandIds.DecreaseVolume] = ["Down"],
            [CommandIds.Mute] = ["M"],
            [CommandIds.Fullscreen] = ["F", "F11"],
            [CommandIds.Snapshot] = ["Shift+S"],
            [CommandIds.Effects] = ["Ctrl+E"],
            [CommandIds.MediaInformation] = ["Ctrl+I"],
            [CommandIds.CodecInformation] = ["Ctrl+J"],
            [CommandIds.Messages] = ["Ctrl+M"],
            [CommandIds.Preferences] = ["Ctrl+P"],
            [CommandIds.Playlist] = ["Ctrl+L"],
            [CommandIds.MinimalInterface] = ["Ctrl+H"],
            [CommandIds.Shortcuts] = ["F1"],
            [CommandIds.About] = ["Shift+F1"],
            [CommandIds.JumpLeft5] = ["Left"],
            [CommandIds.JumpRight5] = ["Right"],
            [CommandIds.JumpLeft3] = ["Shift+Left"],
            [CommandIds.JumpRight3] = ["Shift+Right"],
            [CommandIds.JumpLeft10] = ["Alt+Left"],
            [CommandIds.JumpRight10] = ["Alt+Right"],
            [CommandIds.JumpLeft60] = ["Ctrl+Left"],
            [CommandIds.JumpRight60] = ["Ctrl+Right"],
            [CommandIds.JumpLeft300] = ["Ctrl+Alt+Left"],
            [CommandIds.JumpRight300] = ["Ctrl+Alt+Right"],
            [CommandIds.Slower] = ["["],
            [CommandIds.Faster] = ["]"],
            [CommandIds.NormalSpeed] = ["="],
            [CommandIds.EscapeFullscreen] = ["Esc"],
            [CommandIds.SubtitleDelayMinus] = ["G"],
            [CommandIds.SubtitleDelayPlus] = ["H"],
            [CommandIds.AudioDelayMinus] = ["J"],
            [CommandIds.AudioDelayPlus] = ["K"],
            [CommandIds.CycleAspectRatio] = ["A"],
            [CommandIds.CycleCrop] = ["C"],
            [CommandIds.CycleScale] = ["Z"],
            [CommandIds.CycleDeinterlace] = ["D"],
            [CommandIds.CycleAudioTrack] = ["B"],
            [CommandIds.CycleSubtitleTrack] = ["V"],
            [CommandIds.ToggleSubtitles] = ["Shift+V"],
            [CommandIds.ToggleDeinterlace] = ["Shift+D"],
            [CommandIds.CycleAudioDevice] = ["Shift+A"],
            [CommandIds.PreviousChapter] = ["Shift+P"],
            [CommandIds.NextChapter] = ["Shift+N"],
            [CommandIds.AddBookmark] = ["Ctrl+B"],
            [CommandIds.Repeat] = ["L"],
            [CommandIds.Shuffle] = ["R"],
            [CommandIds.ShowPosition] = ["T"],
            [CommandIds.JumpToTime] = ["Ctrl+T"],
        };
}
