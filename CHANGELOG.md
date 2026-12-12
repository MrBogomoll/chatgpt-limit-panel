# Changes

## 2.0.0 — 2026-12-12

- Горизонтальную панель можно закрепить в верхней строке ChatGPT или после названия чата. При первом запуске она появляется в верхней строке. Вертикальная и горизонтальная панели также поддерживают свободное размещение.
- В верхней строке панель можно перетаскивать между меню и кнопками окна. Она запоминает положение. Команда **Расположение → Расположение по умолчанию** возвращает её к началу строки сразу за меню.
- Щелчок левой кнопкой переключает полный, компактный и ультракомпактный виды. При сужении окна панель выбирает размер, который помещается в строке, а при расширении возвращается к выбранному виду.
- Чтобы увидеть лимиты, сбросы и кредиты, нажмите правой кнопкой на горизонтальную панель и выберите **Подробности**.
- Если известен только счётчик сбросов, панель повторно запрашивает срок через две секунды. Если срок по-прежнему неизвестен, панель показывает количество сбросов без прочерков.
- При запуске в фоне панель пропускает прозрачное служебное окно ChatGPT с тем же заголовком и находит основное окно.

## 1.9.1 — 2026-11-24

- Окно обновления следует теме панели: без белой верхней полосы, с читаемыми кнопками при наведении и нажатии.
- При установке виден индикатор работы. Окно можно скрыть без отмены установки и снова открыть из меню панели.
- Точку обновления можно выключить в настройках. По умолчанию она включена.

## 1.9.0 — 2026-11-24

- Небольшая бирюзовая точка на панели сообщает о новом стабильном выпуске. В самом узком виде точка расположена слева от полоски.
- Локальная установка через штатный установщик поддерживает обновление одной кнопкой. Панель проверяет архив и перезапускается; ChatGPT остаётся открытым.

## 1.8.3 — 2026-11-24

- Исправлена утечка памяти при опросе панели задач Windows. Панель не перерисовывает одинаковые данные каждую секунду.
- В локальном журнале сбоев указаны этап и время ожидания последних попыток обновления лимитов. Токены и содержимое ответов не записываются.

## 1.8.2 — 2026-11-18

- Панель обновляет лимиты сразу после сигнала Windows о восстановлении подключения.
- Пока данные устарели, панель повторяет запрос через пять секунд после ошибки или тайм-аута. После успешного ответа возвращается обычный интервал.
- Локальный журнал хранит десять последних сбоев, включая короткие сбои до появления «устар.».

## 1.8.1 — 2026-11-18

- При кратком сбое панель повторяет запрос лимитов через две секунды перед показом «устар.».
- Во время сбоя панель сохраняет последние значения и продолжает опрос. Первый успешный ответ автоматически снимает предупреждение.

## 1.8.0 — 2026-11-17

- Automatically hide confirmed absent Pro five-hour limits, allow both blocks with infinity or weekly-only, and use the weekly frame when short limits are absent.
- Add a persisted taskbar choice between quota percentages and Codex credit balance.
- Stop copying the entire Codex configuration into installer-generated sources; verify synthetic-secret boundaries.


## 1.7.8 — 2026-11-11

- Show only ChatGPT Limit Panel in the tray tooltip, including after quota updates and language changes.

## 1.7.7 — 2026-11-07

- Add plugin removal under the control card's collapsed settings, outside the panel context menu. Opening or cancelling the separate confirmation window does not uninstall anything.
- Stop the monitor, validate and remove its own launch task, close only verified MCP processes, uninstall through the native plugin CLI, and optionally remove panel preferences.
- Validate generated copies against strict inventories and installer SHA-256 receipts. Preserve changed or unrelated files and report incomplete cleanup.
- Replace the manual uninstall walkthrough with the new two-step flow; retain instructions for older releases.
- Explain how to open the plugin control card through an @ mention and a chat request, including in the ZIP instructions.

## 1.7.6 — 2026-11-07

- Give the bare ultracompact quota bars matching 8 px top and bottom insets so the upper bar stays clear of the rounded frame. Keep the panel compact and preserve optional reset block dimensions.
- Refresh the Russian and English descriptions and render separate comparison images for reset, credit and indicator combinations.

## 1.7.5 — 2026-11-07

- Remove the stale label and its reserved space from ultra mode. Keep stale data dimmed and retain the shared warning in full/compact modes.
- Keep fast tracking active through the complete native move/resize interaction and accept client-area resize notifications.
- Learn a bottom-anchored footer only from matching verified receipts at different heights. Project confirmed footer positions between accessibility updates, while retaining conservative handling for unverified, stale, changed or width-mismatched maps.

## 1.7.4 — 2026-11-07

- Shorten full and compact panels to fit their content, keeping the quota divider gap between 4 and 6 px instead of expanding empty space.
- Show one shared stale label at the top in every mode, replacing per-row and footer labels. The label appears inside reserved top space without resizing the panel or moving its contents.
- Keep the 8 px bottom inset and readable credit labels across modes and optional block combinations.
- Account for the temporary stale header in safe placement, floating layout and live diagnostics; respect custom positions in diagnostic checks.

## 1.7.3 — 2026-11-07

- Restore the readable Credits label in full and compact views; keep only the balance in ultra.
- Reserve a 3 px inset around credit content and at least 4 px between quota bars and the row divider.
- Align the last visible content 8 px above the bottom edge in all three modes, including stale states and optional content combinations.
- Give compact content sufficient height without shrinking quota text. Remove invisible stale labels from fresh full-mode layout.

## 1.7.2 — 2026-11-07

- Use the same 4 px quota bar thickness in full, compact and ultra modes.
- Use a simple 14 px C mark for credits in full and compact modes; ultra shows only the balance and reserves the full content width for large values.
- Replace left/right placement choices with Reset position for the draggable taskbar indicator, consistently in panel, tray and indicator menus. Remove the redundant status line.
- Preserve saved manual placement until an explicit reset; reset restores automatic default placement without disabling percentages.

## 1.7.1 — 2026-11-07

- Replace the abbreviated credits label with a monochrome vector coin, alongside the balance in ultra mode and above it in larger modes. Preserve accessible names and exact balance tooltips.
- Group panel settings into Content, Appearance, Placement and Settings; keep refresh, reset details, update checks, pause and stop directly accessible. Group content and placement consistently in the tray menu.
- Rename panel size and data refresh controls to make their purpose clearer.

## 1.7.0 — 2026-11-07

- Default fresh installations to bars and outline while preserving saved indicator choices.
- Add an optional reset block above quotas: count/date/time in full mode, count/date in compact, count only in ultra; persist visibility in panel and tray menus.
- List individual available reset expirations in a read-only submenu, ordered by expiry, with orange warnings at 10 days or less and red at 3 days or less. Mark unknown, incomplete and stale data explicitly.
- Add an independently optional Codex credits block between resets and quotas in all three modes, with precise balance tooltips. API billing balance is not supplied by this data source.
- Use one lighter 2 px divider before main quotas in full and compact modes; keep ultra and internal separators thin. Account for both optional blocks in safe placement.

## 1.6.1 — 2026-10-30

- Automatically relocate a stopped, verified launch task when the plugin installation path changes, preserving task and autostart settings.
- Recognize supported previous package paths without requiring the old files, while rejecting unrelated, running or concurrently replaced tasks.
- Simplify the bilingual upgrade guide to stop, replace ZIP and start.

## 1.6.0 — 2026-10-30

- Add optional unpinned placement inside the ChatGPT window, preserving bounds, saved positions and sidebar repinning.
- Keep unpinning and position reset beside the sidebar instead of jumping to the centre.
- Add a separate sidebar background opacity slider, independent of taskbar transparency and preserving opaque content.

## 1.5.0 — 2026-10-30

- Add an optional live tray icon with actual 5-hour and weekly quota bars, shared outline settings, and persisted opt-in.
- Keep live tray quota refreshing independently of ChatGPT window and taskbar visibility, respecting pause and stop.
- Use the branded full-color alpha tray icon and shared themed tray menu.
- Use muted taskbar-menu separators and put Stop panel at the bottom of the tray menu.

## 1.4.4 — 2026-10-29

- Keep the taskbar indicator attached during automatic taskbar hiding and revealing.

## 1.4.3 — 2026-10-29

- Migrate settings and diagnostic files to the ChatGPTLimitPanel directory, preserving preferences and language.
- Simplify the bilingual package replacement guide and remove obsolete version-specific instructions.

## 1.4.2 — 2026-10-29

- Remove sidebar flicker during horizontal and vertical window resizing, including height growth and shrinkage.
- Preserve sidebar visibility when restoring a maximized window.
- Hide the sidebar during the Windows 11 Snap preview and restore it on exit.
- Windows 10 compatibility remains under investigation.

## 1.4.1

- Select ultracompact automatically when a smaller window or measured free gap cannot fit compact view, preserving the preferred view on growth.
- Keep verified relative rail coordinates during pure translation and reject changed/partially acquired geometry.
- Windows 11 Snap preview handling remains under investigation.

## 1.4.0 — 2026-10-28

- Add saved draggable taskbar and sidebar positions with occupied-control clearance.
- Fix vertical taskbar free-space allocation and redundant Start11 layout occupancy.
- Reduce process-identification and accessibility-query overhead.
- Keep the sidebar in its working independent nonactivating window and preserve preferences.
- Record remaining automatic-size and Windows11 dragging/Snap limitations in [known issues](docs/KNOWN-ISSUES.md).

## 1.3.2 — 2026-10-28

- Check updates against the primary public repository containing source and releases.

## 1.3.1 — 2026-10-28

- Use the current ChatGPT Limit Panel name for the MCP server in plugin settings.

## 1.3.0 — 2026-10-28

- Add stable taskbar indicators and background refresh with the app window closed.
- Fix game/Start/Start11 visibility and transparent child composition.
- Add background transparency controls and complete current file branding.

## 1.1.0 — 2026-10-25

- Add **Check for updates** to the panel context menu and plugin control card.
- Compare the installed version with the latest stable GitHub release and offer
  **Open release** when a newer Windows build is available.
- Show distinct up-to-date, installed-ahead, timeout, connection and request-limit
  results in Russian and English, with light and dark native dialogs.
- Keep updates manual; no Git installation or GitHub sign-in is required.

## 1.0.1 — 2026-10-25

- Keep the panel visible when ChatGPT loses focus. Follow the target window's
  stacking order, including its normal/topmost band, without a foreign owner
  or input attachment. Other applications can cover both windows normally.
- Follow rapid window movement directly from native location events. A
  temporary 16 ms geometry timer fills event gaps while idle discovery stays
  at 200 ms. Native event hooks now subscribe only to the required event ranges.
- Defer preview rendering and diagnostic writes during movement, including
  incoming quota freshness updates. Flush the latest state when movement ends.
- Preserve hiding on minimize, close, cloaking and pause; retain no-activation
  behavior, menu layering, settings, themes, languages and autostart preference.
