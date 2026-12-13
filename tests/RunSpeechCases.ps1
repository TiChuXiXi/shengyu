#Requires -Version 7.0
# Offline SAPI fixtures for the voices installed on this workstation.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path $PSScriptRoot)
$folder=New-Item -ItemType Directory -Path '.build/pron' -Force
$voice=New-Object -ComObject SAPI.SpVoice
$english=@("Codex, Codex, Codex.","Chat G P T. Chat GPT. GPT.","Gemini. Gemini. Gemini.","I am a student.","Today's meeting starts at ten.","Please open the terminal and read me the first paragraph.","Use Codex with ChatGPT and Gemini.")
$chinese=@("请用 Codex 再看一下这个项目。","我在用 Chat GPT 和 Gemini。","请使用 readme 文档来阅读详细的项目信息。","今天天气不错，请帮我把文件放到桌面。","请使用 G P T 润色这段英文。")
foreach($tag in 'David','Zira','Huihui'){
    $speaker=$voice.GetVoices() | Where-Object { $_.GetDescription() -match $tag } | Select-Object -First 1
    if(!$speaker){throw "Missing SAPI voice $tag"}
    $voice.Voice=$speaker
    $sentences=if($tag -eq 'Huihui'){$chinese}else{$english}
    for($i=0;$i -lt $sentences.Length;$i++){
        $stream=New-Object -ComObject SAPI.SpFileStream
        $format=New-Object -ComObject SAPI.SpAudioFormat
        $format.Type=18
        $stream.Format=$format
        $stream.Open((Join-Path $folder.FullName "$tag$i.wav"),3,$false)
        try{
            $voice.AudioOutputStream=$stream
            [void]$voice.Speak($sentences[$i],0)
        } finally { $stream.Close() }
    }
}
& 'tests/bin/Release/net8.0-windows/win-x64/Verify.exe' --audio-terms $folder.FullName
if ($LASTEXITCODE) {throw "Speech regression failed"}
