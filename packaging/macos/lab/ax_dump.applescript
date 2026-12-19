-- F0.4 on macOS: what VoiceOver receives from a window. Role, title and description of every
-- element, then the element that has the keyboard focus after each Tab.
-- Usage: osascript ax_dump.applescript <process id> [Tab presses]
on clean(value)
	if value is missing value then return ""
	return value as text
end clean

on describe(uiItem)
	set itemRole to ""
	set itemName to ""
	set itemDescription to ""
	tell application "System Events"
		try
			set itemRole to my clean(role of uiItem)
		end try
		try
			set itemName to my clean(name of uiItem)
		end try
		try
			set itemDescription to my clean(description of uiItem)
		end try
	end tell
	return itemRole & " | " & itemName & " | " & itemDescription
end describe

on run argv
	set processId to (item 1 of argv) as integer
	set presses to 0
	if (count of argv) > 1 then set presses to (item 2 of argv) as integer
	set report to ""
	tell application "System Events"
		set appProcess to first process whose unix id is processId
		repeat with uiItem in (entire contents of window 1 of appProcess)
			set report to report & my describe(uiItem) & linefeed
		end repeat
		if presses > 0 then
			set frontmost of appProcess to true
			delay 1
			repeat with press from 1 to presses
				key code 48
				delay 0.7
				try
					set focusedItem to value of attribute "AXFocusedUIElement" of appProcess
					set report to report & "focus " & press & ": " & my describe(focusedItem) & linefeed
				on error errorText
					set report to report & "focus " & press & ": " & errorText & linefeed
				end try
			end repeat
		end if
	end tell
	return report
end run