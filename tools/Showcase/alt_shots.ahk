; Usage: AutoHotkey64.exe alt_shots.ahk <name> <steps>
; Holds Alt, captures shots/<name>_0.png, then <steps> times: wheel down (next stat) + capture <name>_N.png. Releases Alt.
#Requires AutoHotkey v2.0
name := A_Args.Length >= 1 ? A_Args[1] : "alt"
steps := A_Args.Length >= 2 ? Integer(A_Args[2]) : 1
shot := 'powershell -ExecutionPolicy Bypass -File "' A_ScriptDir '\shot.ps1" '
Send "{LAlt down}"
Sleep 1500
RunWait shot name "_0", , "Hide"
Loop steps {
    Send "{WheelDown}"
    Sleep 1200
    RunWait shot name "_" A_Index, , "Hide"
}
Send "{LAlt up}"
