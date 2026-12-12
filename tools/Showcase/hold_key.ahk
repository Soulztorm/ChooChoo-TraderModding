; Usage: AutoHotkey64.exe hold_key.ahk <key> <ms>   e.g. LAlt 6000
#Requires AutoHotkey v2.0
key := A_Args.Length >= 1 ? A_Args[1] : "LAlt"
ms := A_Args.Length >= 2 ? Integer(A_Args[2]) : 5000
Send "{" key " down}"
Sleep ms
Send "{" key " up}"
