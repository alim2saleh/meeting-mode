# Meeting mode

A Windows 11 button that frees up your PC for a meeting, and puts everything back when the meeting ends.

<img src="docs/button.png" width="360" alt="The Meeting mode button in Quick Settings"> <img src="docs/panel.png" width="360" alt="The Meeting mode panel">

## What it does

- Adds a **Meeting mode** button next to Wi-Fi and Bluetooth. You can drag it to any place, like the other buttons.
- You tick the programs that should keep running. The rest are paused where they are, not closed.
- Chrome and Edge are not paused: their tabs only slow down.
- When you press **End meeting**, the paused programs carry on from where they stopped.
- Follows the Windows display language: Arabic, or English for any other language.
- The program itself sends nothing anywhere. Its settings stay on your PC.

## Install

1. Download `MeetingModeSetup.exe` from [Releases](../../releases).
2. Run it and press **Install**.

It needs 64-bit Windows 11, and the internet the first time. The button relies on [Windhawk](https://windhawk.net), a free program; setup installs it if it is missing.

The file is not signed, so Windows may say the publisher is unknown. If you trust it, press **More info**, then **Run anyway**.

To remove it: Settings > Apps > Meeting mode. Windhawk stays and can be removed the same way.

## Good to know

- Save your work before you start. A paused program does not save or sync until it is resumed.
- The button lives inside Windows' own panel, so a big Windows update can break it until a new version comes out. The program still opens from the Start menu.
- So far it has only been tested on one PC (Windows 11 Pro, build 26300).

## Build

With Windhawk 1.7.3 installed:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

## License

[GPL-3.0](LICENSE). The button is derived from "Quick Share Tile" 1.0.0 by [ThePsychof](https://github.com/ThePsychof). Setup carries the official, unchanged installer of [Windhawk](https://github.com/ramensoftware/windhawk) (GPL-3.0).

---

<div dir="rtl">

# وضع الاجتماع

زرار في ويندوز 11 بيفضّي الجهاز للاجتماع، ويرجّع كل حاجة زي ما كانت لما الاجتماع يخلص.

## بيعمل إيه

- بيضيف زرار **Meeting mode** جنب الواي فاي والبلوتوث، وتقدر تسحبه لأي مكان زي باقي الزراير.
- بتعلّم على البرامج اللي تفضل شغالة، والباقي بيقف مكانه من غير ما يتقفل.
- كروم والإيدج مش بيقفوا، تاباتهم بتتهدّى بس.
- لما تدوس **خلصت الاجتماع**، البرامج بتكمّل من مكان ما وقفت.
- الكلام بيمشي مع لغة الويندوز: عربي، أو إنجليزي لأي لغة تانية.
- مفيش أي بيانات بتتبعت لحد، والإعدادات بتفضل على جهازك.

## التسطيب

1. نزّل `MeetingModeSetup.exe` من [Releases](../../releases).
2. افتحه ودوس **سطّب**.

محتاج ويندوز 11 (64 بت)، وإنترنت أول مرة. الزرار بيعتمد على برنامج مجاني اسمه [Windhawk](https://windhawk.net)، ولو مش موجود بيتسطب معاه.

الملف مش موقّع، فممكن ويندوز يقول إن الناشر مش معروف. لو واثق فيه دوس **More info** وبعدين **Run anyway**.

لإزالته: Settings > Apps > Meeting mode.

## خد بالك

- احفظ شغلك قبل ما تبدأ. البرنامج الواقف مش بيحفظ ولا بيزامن لحد ما يرجع.
- الزرار جوه لوحة ويندوز نفسها، فتحديث كبير ممكن يوقفه لحد ما تنزل نسخة جديدة. البرنامج نفسه بيفتح من قايمة Start.
- لحد دلوقتي اتجرّب على جهاز واحد بس.

</div>
