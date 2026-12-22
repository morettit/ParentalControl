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

-- "entire contents" stops at the window of an Avalonia application: the walk follows AXChildren.
on walk(uiItem, depth)
	set report to my describe(uiItem) & linefeed
	if depth > 30 then return report
	set childItems to {}
	tell application "System Events"
		try
			set childItems to UI elements of uiItem
		end try
	end tell
	repeat with childItem in childItems
		set report to report & my walk(childItem, depth + 1)
	end repeat
	return report
end walk

on run argv
	set processId to (item 1 of argv) as integer
	set presses to 0
	if (count of argv) > 1 then set presses to (item 2 of argv) as integer
	tell application "System Events"
		set appProcess to first process whose unix id is processId
		set appWindow to window 1 of appProcess
	end tell
	set report to my walk(appWindow, 0)
	if presses > 0 then
		tell application "System Events"
			set frontmost of appProcess to true
		end tell
		delay 1
		repeat with press from 1 to presses
			tell application "System Events"
				key code 48
			end tell
			delay 0.7
			try
				tell application "System Events"
					set focusedItem to value of attribute "AXFocusedUIElement" of appProcess
				end tell
				set report to report & "focus " & press & ": " & my describe(focusedItem) & linefeed
			on error errorText
				set report to report & "focus " & press & ": " & errorText & linefeed
			end try
		end repeat
	end if
	return report
end run