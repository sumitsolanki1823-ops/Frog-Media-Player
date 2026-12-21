param(
    [Parameter(Mandatory = $true)]
    [string]$PublishDirectory,
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"

$pluginRoot = Join-Path $PublishDirectory "libvlc\$Runtime\plugins"
$requiredPlugins = @(
    "codec\libavcodec_plugin.dll",
    "codec\libflac_plugin.dll",
    "codec\libmpg123_plugin.dll",
    "codec\libopus_plugin.dll",
    "codec\libvorbis_plugin.dll",
    "codec\libfluidsynth_plugin.dll",
    "demux\libmp4_plugin.dll",
    "demux\libmkv_plugin.dll",
    "demux\libavi_plugin.dll",
    "demux\libasf_plugin.dll",
    "demux\libts_plugin.dll",
    "demux\libps_plugin.dll",
    "demux\libogg_plugin.dll",
    "demux\libwav_plugin.dll",
    "demux\libaiff_plugin.dll",
    "demux\libmod_plugin.dll",
    "demux\libcaf_plugin.dll",
    "demux\libtta_plugin.dll",
    "demux\libvoc_plugin.dll",
    "audio_output\libmmdevice_plugin.dll",
    "audio_output\libwasapi_plugin.dll",
    "audio_output\libdirectsound_plugin.dll",
    "audio_output\libwaveout_plugin.dll"
)
$missingPlugins = @($requiredPlugins | Where-Object { -not (Test-Path (Join-Path $pluginRoot $_)) })

if ($missingPlugins.Count -gt 0) {
    throw "LibVLC $Runtime runtime is missing required codec/container/audio-output plugins: $($missingPlugins -join ', ')"
}

Write-Host "Verified LibVLC $Runtime codec, demux, and audio-output plugins."
