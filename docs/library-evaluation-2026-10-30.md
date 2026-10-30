# PDF, WebView and calendar library evaluation

Reviewed 2026-10-30 against .NET 10, Avalonia 12.1.4, proprietary distribution, Windows/macOS/Linux, keyboard/localization/accessibility requirements and hostile attachment/mail handling. This is source/package review, not runtime certification. No dependency was installed, adopted or added to central package management.

| Library | Recommendation | Appropriate role |
|---|---|---|
| PdfLibCore | **Candidate for S7; do not ship as-is** | PDF page rasterization for attachment previews/thumbnails, behind an App.Imaging implementation. It is not a complete Avalonia viewer. |
| OutSystems/WebView | **Do not replace the selected native WebView** | Potential future CEF fallback only if S1 demonstrates a concrete native-engine blocker and a separate ADR justifies it. |
| SaverinOnRails/AvaloniaCalendarView | **Exclude from the dependency plan** | Its visual feature set is relevant, but licensing, compatibility and correctness gaps make adoption inappropriate now. |

## PdfLibCore

The MIT wrapper exposes documents/pages and bitmap rendering; this fits ATT-5/ATT-8 without changing Magick.NET's approved raster role. The .NET Standard targets can be referenced by .NET 10, but that does not validate native loading. Latest stable NuGet observed: **2.5.0, 2023-04-12**. Source inspected at `6b155b257e49ac02da2bc33f52c4f199d50cf5bf`; repository metadata reports the last push on 2024-10-30.

Its native dependency floor is PDFium **114.0.5705** across the Windows/Linux/macOS packages. Source still declares the 114 family. This old baseline needs a deliberate native update/ABI/security-maintenance assessment; a fresh wrapper build or compatible target framework is insufficient. No claim is made that a particular newer native build is compatible or that a vulnerability check has passed.

The stream constructor seeks to the beginning and copies the entire stream into memory. Waraka would need bounded input and page/pixel budgets, deterministic native disposal, background rendering and evaluation of crash/timeout isolation. A cancellation token alone cannot terminate an arbitrary native render. Do not enable document JavaScript, actions, external resources or interactive form execution. Native PDFium and third-party notices require their own review in addition to the wrapper's MIT license.

Use only as a rendering backend if S7 passes. Page navigation, zoom, loading/error/password states, keyboard commands, localization and accessibility would still be Waraka UI work. Do not import the optional Magick bridge unchanged: its inspected project references Magick.NET 13.3.0, while Waraka pins 15.0.0. The core bitmap output can be adapted without that bridge.

Sources: [repository/example](https://github.com/jbaarssen/PdfLibCore), [stable package/dependencies](https://www.nuget.org/packages/PdfLibCore/2.5.0), [project at reviewed commit](https://github.com/jbaarssen/PdfLibCore/blob/6b155b257e49ac02da2bc33f52c4f199d50cf5bf/src/PdfLibCore/PdfLibCore.csproj), [stream loading](https://github.com/jbaarssen/PdfLibCore/blob/6b155b257e49ac02da2bc33f52c4f199d50cf5bf/src/PdfLibCore/PdfDocument.cs).

## OutSystems/WebView

This Apache-2.0 control wraps CEF/CefGlue and exposes resource interception. It can support embedded HTML, but introduces a bundled browser, subprocess/native deployment and a browser-patching responsibility. The documented platform matrix also marks Linux ARM64 as working with issues.

NuGet's live version index/registration reports **WebViewControl-Avalonia 3.120.14**, published **2026-10-30**; cached gallery results still showed 3.120.13 during this review. The inspected source commit `7bf6ba4275e572515d58f932bd46c7cc459ce6b4` targets .NET 8 with **Avalonia 11.0.10** and **CefGlue 120.6099.215**. Its package dependency ranges are lower bounds, not proof of Avalonia 12 compatibility or current Chromium security coverage. A current wrapper release does not itself update that browser baseline.

Waraka already has the owner-approved native-engine candidate under T-20/ADR 0002. Keep that decision. If a CEF fallback becomes necessary, first prove Avalonia 12 compatibility, a maintained native engine, architecture/distro coverage, package/process footprint, isolated ephemeral storage, script-off/resource blocking, absence of unwanted background networking and all bundled licenses. JavaScript evaluation/bridging features are unnecessary for reading mail and do not replace the sanitizer/host policy.

Sources: [upstream platform/features](https://github.com/OutSystems/WebView), [reviewed build properties](https://github.com/OutSystems/WebView/blob/7bf6ba4275e572515d58f932bd46c7cc459ce6b4/Directory.Build.props), [live NuGet version index](https://api.nuget.org/v3-flatcontainer/webviewcontrol-avalonia/index.json), [3.120.14 registration](https://api.nuget.org/v3/registration5-gz-semver2/webviewcontrol-avalonia/3.120.14.json).

## AvaloniaCalendarView

The WIP control offers day/week/month views, multiday events and pointer-based move/resize. At commit `44f254b87ed8f8e1e7f6d858938a46189335cf4e`, its project targets .NET 9 and **Avalonia 11.3.0-beta1**. No license file or explicit project license was found in the inspected repository tree, and GitHub's license metadata is empty. No NuGet package was located under `AvaloniaCalendarView`; that exact package ID returned 404. These are findings about the inspected repository/package name, not a claim about every possible fork or alias.

The month implementation hard-codes English weekdays and four/five rows, leaving six-row months unsupported by that grid. Event values use DateTime without an IANA-zone model. An adapter could translate NodaTime at the UI boundary, but would not supply recurrence, DST handling or reminders. Keyboard/automation/RTL behavior would also need independent evidence and likely substantial work. Do not copy or vendor its code without explicit licensing and a fresh assessment.

Keep the planned Avalonia calendar presentation with iCal.NET/NodaTime for recurrence and time handling. This widget would not replace that domain engine even if it were later made suitable.

Sources: [repository/WIP features](https://github.com/SaverinOnRails/AvaloniaCalendarView), [project](https://github.com/SaverinOnRails/AvaloniaCalendarView/blob/44f254b87ed8f8e1e7f6d858938a46189335cf4e/AvaloniaCalendarView/AvaloniaCalendarView.csproj), [month implementation](https://github.com/SaverinOnRails/AvaloniaCalendarView/blob/44f254b87ed8f8e1e7f6d858938a46189335cf4e/AvaloniaCalendarView/CalendarMonthView.cs), [event model](https://github.com/SaverinOnRails/AvaloniaCalendarView/blob/44f254b87ed8f8e1e7f6d858938a46189335cf4e/AvaloniaCalendarView/CalendarEvent.cs).
