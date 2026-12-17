# VHS script: renders install-savefix.png. Run all tapes with: pwsh eng/screens.ps1
Output docs/screens/install-savefix.gif
Output artifacts/screens/install-savefix.txt
Set Shell bash
Set FontSize 18
Set Columns 117
Set Rows 37
Set Padding 24
Set Margin 24
Set MarginFill "#161b22"
Set BorderRadius 10
Set WindowBar Colorful
Set Theme { "name": "Relight", "black": "#0b0f17", "red": "#e5484d", "green": "#60a5fa", "yellow": "#f2c14e", "blue": "#4fa8f5", "magenta": "#b392f0", "cyan": "#4fc3f7", "white": "#d7dce5", "brightBlack": "#8a8f98", "brightRed": "#e5484d", "brightGreen": "#60a5fa", "brightYellow": "#f2c14e", "brightBlue": "#4fa8f5", "brightMagenta": "#b392f0", "brightCyan": "#4fc3f7", "brightWhite": "#ffffff", "background": "#0b0f17", "foreground": "#d7dce5", "selection": "#1f2a3d", "cursor": "#4fa8f5" }
Hide
Type `export SCENE=observed PATH="$PWD/artifacts/screens/bin:$PATH" PS1='> '; clear`
Enter
Show
Type "relight install --save-fix on --yes"
Enter
Sleep 3s
Screenshot docs/screens/install-savefix.png
