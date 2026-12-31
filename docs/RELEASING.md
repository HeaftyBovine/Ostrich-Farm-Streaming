# Releasing a version

GitHub builds the Windows program and the installer. Nothing has to be installed on your computer for that.

1. Raise `config/version` in `game/project.godot`, for example to `1.0.1`.
2. Add a part for it at the top of `game/config/changelog.md`. It becomes the release text and the update log in the app.
3. Commit, then add the tag and push both:

       git commit -am "Ostrich Farm 1.0.1"
       git tag v1.0.1
       git push origin main v1.0.1

4. After about ten minutes there is a **draft** under Releases on GitHub. Download the installer from it and try it.
5. Press **Publish release**. From then on, everybody's app offers the new version within a day.

A version with a dash, such as `1.0.0-rc.1`, becomes a pre-release. Apps never offer those by themselves.

## How the app finds updates

- `game/config/release.json` names the repository. The app asks GitHub for its latest release shortly after the start and then once a day. That can be switched off under App and storage.
- It only offers a file called `OstrichFarm-Setup-VERSION.exe` from this repository, and only accepts it if size and SHA-256 are what GitHub states.
- It downloads after a click on Download, and installs after another click.
- If you rename the repository or make it private, installed apps no longer find updates.

## Reports and suggestions

`feedbackForm` in the same file is the link of the form. Use its pre-filled link (three-dot menu in the form editor), with Problem chosen, `MESSAGE` in the message field and `DETAILS` in the details field if there is one. The app replaces those words. With the ordinary link it copies the text, and the person pastes it.

## Signing

The installer is not signed, so Windows may show "Windows protected your PC" for a new file. People then have to choose More info, Run anyway. A code signing certificate avoids that. It costs money and is tied to your legal name or company.

## Building it yourself

`tools/release.sh Windows` on Linux or in WSL. It needs Godot 4.8 (.NET) with export templates, the .NET 10 SDK and NSIS 3. `tools/icon/icon.py` draws the icon.
