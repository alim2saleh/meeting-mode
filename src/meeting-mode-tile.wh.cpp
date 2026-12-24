// ==WindhawkMod==
// @id              meeting-mode-tile
// @name            Meeting Mode Tile
// @description     Adds a Quick Settings button that opens the Meeting Mode panel.
// @version         1.0.16
// @author          Meeting Mode
// @include         ShellHost.exe
// @architecture    x86-64
// @compilerOptions -DWIN32_LEAN_AND_MEAN -lruntimeobject -lole32 -loleaut32 -lshell32 -luuid
// @license         GPL-3.0-only
// ==/WindhawkMod==
// ==WindhawkModReadme==
/*
# Meeting Mode Tile

Adds a button among the Quick Settings tiles that opens Meeting Mode. It can be
dragged like the other tiles. Disabling the mod removes it.

Derived from "Quick Share Tile" 1.0.0 by ThePsychof (https://github.com/ThePsychof),
which itself uses parts of "refined-quick-settings-and-sound". Both are
GPL-3.0-only, so this file is GPL-3.0-only too.

Changes from the original (2026-12-24): adds its own button to the tile list
instead of replacing the Nearby sharing tile, supports dragging, and opens a
configurable program.
*/
// ==/WindhawkModReadme==

// ==WindhawkModSettings==
/*
- programPath: 'C:\Program Files\Meeting Mode\MeetingMode.exe'
  $name: Program to open
- title: Meeting mode
  $name: Button label
- logTree: false
  $name: Log the visual tree
  $description: Writes the Quick Settings layout to the mod log (for troubleshooting).
*/
// ==/WindhawkModSettings==

#include <windows.h>
#include <unknwn.h>
#include <shellapi.h>

#ifdef GetCurrentTime
#undef GetCurrentTime
#endif

#include <algorithm>
#include <atomic>
#include <cmath>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <vector>

#include <windhawk_api.h>
#include <windhawk_utils.h>

#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <winrt/Windows.UI.Xaml.Automation.Provider.h>
#include <winrt/Windows.UI.Xaml.Automation.Peers.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Controls.Primitives.h>
#include <winrt/Windows.UI.Input.h>
#include <winrt/Windows.UI.Xaml.Input.h>
#include <winrt/Windows.UI.Xaml.Media.h>

namespace xaml = winrt::Windows::UI::Xaml;
namespace media = winrt::Windows::UI::Xaml::Media;
namespace controls = winrt::Windows::UI::Xaml::Controls;
namespace automation = winrt::Windows::UI::Xaml::Automation;

namespace {

constexpr wchar_t kTileName[] = L"MeetingModeTile";
constexpr wchar_t kToggleClass[] = L"ControlCenter.PaginatedToggleButton";
constexpr wchar_t kGlyph[] = L"\uE769";  // Pause, Segoe Fluent Icons
constexpr double kIconSize = 16;

using ViewGotFocus = int(WINAPI*)(void*, void*);
using LoadLibraryExFn = HMODULE(WINAPI*)(LPCWSTR, HANDLE, DWORD);
using CoreDispatcher = winrt::Windows::UI::Core::CoreDispatcher;

ViewGotFocus g_viewGotFocusOriginal = nullptr;
LoadLibraryExFn g_loadLibraryExOriginal = nullptr;
std::atomic<bool> g_stopping{false};
std::atomic<int> g_controlCenterHookState{0};
thread_local bool g_inViewGotFocus = false;
std::mutex g_viewsMutex;
std::mutex g_hookInstallMutex;

// ---------------------------------------------------------------------------
// Settings
// ---------------------------------------------------------------------------

struct Settings {
    std::wstring programPath;
    std::wstring title;
    bool logTree = false;
};

Settings g_settings;

void LoadSettings() {
    g_settings.programPath =
        WindhawkUtils::StringSetting::make(L"programPath").get();
    g_settings.title = WindhawkUtils::StringSetting::make(L"title").get();
    if (g_settings.title.empty()) {
        g_settings.title = L"Meeting mode";
    }
    // The default name follows the display language of Windows.
    if (g_settings.title == L"Meeting mode" &&
        PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_ARABIC) {
        g_settings.title = L"\u0648\u0636\u0639 \u0627\u0644\u0627\u062C\u062A\u0645\u0627\u0639";
    }
    g_settings.logTree = Wh_GetIntSetting(L"logTree") != 0;
}

bool FileExists(std::wstring const& path) {
    DWORD attributes = GetFileAttributesW(path.c_str());
    return attributes != INVALID_FILE_ATTRIBUTES &&
           !(attributes & FILE_ATTRIBUTE_DIRECTORY);
}

void LaunchProgram() {
    if (!FileExists(g_settings.programPath)) {
        Wh_Log(L"Program does not exist: %s",
               g_settings.programPath.c_str());
        return;
    }

    SHELLEXECUTEINFOW info{};
    info.cbSize = sizeof(info);
    info.fMask = SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI;
    info.lpVerb = L"open";
    info.lpFile = g_settings.programPath.c_str();
    info.nShow = SW_SHOWNORMAL;
    if (!ShellExecuteExW(&info)) {
        Wh_Log(L"Launching the program failed (error %lu): %s", GetLastError(),
               g_settings.programPath.c_str());
    }
}

// ---------------------------------------------------------------------------
// Visual tree helpers
// ---------------------------------------------------------------------------

template <typename Predicate>
xaml::FrameworkElement FindElement(xaml::DependencyObject const& root,
                                   Predicate&& predicate) {
    if (!root) {
        return nullptr;
    }
    if (auto element = root.try_as<xaml::FrameworkElement>()) {
        if (predicate(element)) {
            return element;
        }
    }

    int count = media::VisualTreeHelper::GetChildrenCount(root);
    for (int i = 0; i < count; ++i) {
        if (auto found =
                FindElement(media::VisualTreeHelper::GetChild(root, i), predicate)) {
            return found;
        }
    }
    return nullptr;
}

void LogVisualTree(xaml::DependencyObject const& root, int depth, int maxDepth,
                   int& remaining) {
    if (!root || remaining <= 0) {
        return;
    }

    --remaining;
    if (auto element = root.try_as<xaml::FrameworkElement>()) {
        auto name = element.Name();
        std::wstring indent(static_cast<size_t>(depth) * 2, L' ');
        std::wstring extra;
        if (auto textBlock = element.try_as<controls::TextBlock>()) {
            extra += L" text=\"";
            extra += textBlock.Text().c_str();
            extra += L"\"";
        }
        auto automationName = automation::AutomationProperties::GetName(element);
        if (!automationName.empty()) {
            extra += L" automationName=\"";
            extra += automationName.c_str();
            extra += L"\"";
        }
        Wh_Log(L"%s%s (%s)%s", indent.c_str(),
               name.empty() ? L"(unnamed)" : name.c_str(),
               winrt::get_class_name(element).c_str(), extra.c_str());
    }

    if (depth >= maxDepth) {
        return;
    }
    int count = media::VisualTreeHelper::GetChildrenCount(root);
    for (int i = 0; i < count && remaining > 0; ++i) {
        LogVisualTree(media::VisualTreeHelper::GetChild(root, i), depth + 1,
                      maxDepth, remaining);
    }
}

// ---------------------------------------------------------------------------
// The added row
// ---------------------------------------------------------------------------

// XAML keeps raw pointers to a grid's row definitions, so removing the row at run
// time crashes ShellHost at the next layout pass. Our row therefore stays (empty,
// zero height) when the mod is unloaded, and is found again by this odd MaxHeight.
constexpr double kRowTag = 4321.125;

// Sixth cell: the last one on the first page.
constexpr uint32_t kListPosition = 5;
constexpr PCWSTR kTriesKey = L"listTries116";
constexpr int kTilesPerPage = 6;
constexpr PCWSTR kPositionKey = L"listPosition";

using winrt::Windows::Foundation::IInspectable;
using Items = winrt::Windows::Foundation::Collections::IObservableVector<IInspectable>;

struct AddedTile {
    winrt::weak_ref<controls::Grid> grid;
    // The grid of native tiles, whose bottom border is the divider line. Strong: weak
    // references to XAML elements held only by the tree can be lost.
    controls::Grid divider{nullptr};
    xaml::Thickness dividerThickness{};
    controls::Border tile{nullptr};
    // Set when the button is among the native tiles: their list only accepts native
    // objects, so the view shows a copy of it that also holds our item.
    controls::GridViewItem item{nullptr};
    controls::GridView listView{nullptr};
    Items original{nullptr};
    Items mirror{nullptr};
    std::shared_ptr<bool> syncing;
    winrt::event_token dragToken{};
    winrt::event_token changeToken{};
    winrt::event_token enterToken{};
    winrt::event_token leaveToken{};
    // Strong on purpose: the click handler lives in this DLL and must be detached
    // before the DLL is unloaded, even if XAML still holds the button.
    controls::Button button{nullptr};
    winrt::event_token clickToken{};
};

// Removes every copy of our row, also one left by an earlier load.
void RemoveOurTiles(controls::Grid const& grid) {
    for (uint32_t i = grid.Children().Size(); i-- > 0;) {
        auto element = grid.Children().GetAt(i).try_as<xaml::FrameworkElement>();
        if (element && element.Name() == kTileName) {
            grid.Children().RemoveAt(i);
        }
    }
}

void Dbg(std::wstring const& t) { Wh_Log(L"%s", t.c_str()); }

void SavePosition(Items const& mirror, IInspectable const& item) {
    uint32_t index = 0;
    if (mirror.IndexOf(item, index)) {
        Wh_SetIntValue(kPositionKey, static_cast<int>(index));
    }
}

// The native list plus our item at its remembered place.
std::vector<IInspectable> WithOurItem(Items const& original, IInspectable const& item) {
    std::vector<IInspectable> all;
    for (auto const& native : original) {
        all.push_back(native);
    }
    size_t place = static_cast<size_t>(
        std::max(0, Wh_GetIntValue(kPositionKey, kListPosition)));
    all.insert(all.begin() + std::min(place, all.size()), item);
    return all;
}

// After a drag: give the native list the order shown on screen.
void PushOrder(Items const& mirror, Items const& original, IInspectable const& item) {
    uint32_t target = 0;
    for (auto const& shown : mirror) {
        if (shown == item) {
            continue;
        }
        uint32_t now = 0;
        if (!original.IndexOf(shown, now)) {
            continue;
        }
        if (now != target) {
            original.RemoveAt(now);
            original.InsertAt(target, shown);
            Dbg(L"native moved " + std::to_wstring(now) + L" to " + std::to_wstring(target));
        }
        ++target;
    }
}

void RemoveTile(AddedTile& added) {
    if (added.item) {
        added.listView.DragItemsCompleted(added.dragToken);
        added.original.VectorChanged(added.changeToken);
        SavePosition(added.mirror, added.item);
        if (added.listView.ItemsSource() == added.mirror) {
            added.listView.ItemsSource(added.original);
        }
        added.mirror.Clear();
        added.item.PointerEntered(added.enterToken);
        added.item.PointerExited(added.leaveToken);
        added.item.Content(nullptr);
        added.item = nullptr;
        added.listView = nullptr;
        added.original = nullptr;
        added.mirror = nullptr;
    }
    if (added.divider) {
        added.divider.BorderThickness(added.dividerThickness);
        added.divider = nullptr;
    }
    if (added.button) {
        added.button.Click(added.clickToken);
        added.button = nullptr;
    }
    if (auto grid = added.grid.get()) {
        RemoveOurTiles(grid);
    }
    added.tile = nullptr;
}

class QuickSettingsViewHook {
public:
    explicit QuickSettingsViewHook(xaml::FrameworkElement const& view)
        : view_(winrt::make_weak(view)), dispatcher_(view.Dispatcher()) {}

    xaml::FrameworkElement View() const {
        return view_.get();
    }

    CoreDispatcher Dispatcher() const {
        return dispatcher_;
    }

    bool Attach() {
        auto view = view_.get();
        if (!view) {
            return false;
        }

        try {
            static bool logged = false;  // Once per load is enough.
            if (g_settings.logTree && !logged) {
                logged = true;
                auto layout = FindElement(view, [](xaml::FrameworkElement const& element) {
                    return element.Name() == L"L1Grid";
                });
                int remaining = 1500;
                Wh_Log(L"Quick Settings layout dump");
                LogVisualTree(layout ? layout : view, 0, 32, remaining);
            }
            ApplyTile(view);
            return true;
        } catch (winrt::hresult_error const& error) {
            Wh_Log(L"Quick Settings customization failed: 0x%08X %s",
                   static_cast<unsigned>(error.code()), error.message().c_str());
            return false;
        } catch (...) {
            Wh_Log(L"Quick Settings customization failed with an unexpected error");
            return false;
        }
    }

    void Restore() {
        if (added_) {
            RemoveTile(*added_);
            added_.reset();
            Wh_Log(L"Meeting button removed");
        }
    }

private:
    void ApplyTile(xaml::FrameworkElement const& view) {
        auto grid = FindElement(view, [](xaml::FrameworkElement const& element) {
            return element.Name() == L"L1Grid";
        }).try_as<controls::Grid>();
        if (!grid) {
            Wh_Log(L"L1Grid was not found; nothing changed");
            return;
        }
        if (added_ && added_->item) {
            if (added_->listView.ItemsSource() == added_->mirror) {
                Wh_SetIntValue(kTriesKey, 0);  // Shown and still alive.
                return;
            }
            Dbg(L"source was replaced");
            Restore();
        }
        if (added_) {
            uint32_t index = 0;
            auto tile = added_->tile;
            if (added_->grid.get() == grid && tile &&
                grid.Children().IndexOf(tile, index)) {
                return;  // Already there.
            }
            Restore();
        }

        // The direct child of the grid that holds the native tiles.
        xaml::FrameworkElement toggles{nullptr};
        for (auto const& child : grid.Children()) {
            auto element = child.try_as<xaml::FrameworkElement>();
            if (element && FindElement(element, [](xaml::FrameworkElement const& e) {
                    return e.Name() == L"TogglesGroup";
                })) {
                toggles = element;
                break;
            }
        }
        if (!toggles) {
            Wh_Log(L"TogglesGroup was not found; nothing changed");
            return;
        }
        if (!FileExists(g_settings.programPath)) {
            Wh_Log(L"Program not found; nothing changed: %s",
                   g_settings.programPath.c_str());
            return;
        }

        // Take size and position from a native tile so ours lines up with it.
        double width = 96, height = 48, left = 24;
        auto native = FindElement(toggles, [](xaml::FrameworkElement const& element) {
            return winrt::get_class_name(element) == kToggleClass;
        });
        if (native && native.ActualHeight() > 0) {
            height = native.ActualHeight();
            left = native.TransformToVisual(grid).TransformPoint({0, 0}).X -
                   grid.Padding().Left;
            // A split tile (Wi-Fi) is two half buttons inside one tile.
            if (auto parent = media::VisualTreeHelper::GetParent(native)
                                  .try_as<xaml::FrameworkElement>()) {
                width = std::max(native.ActualWidth(), parent.ActualWidth());
            }
        }

        if (ApplyToNativeList(toggles, native, width, height) != ListResult::Refused) {
            return;
        }

        AddedTile added;
        auto tile = MakeTile(added, std::max(0.0, left), width, height);
        added.grid = winrt::make_weak(grid);
        added.tile = tile;
        RemoveOurTiles(grid);

        int target = -1;
        for (uint32_t i = 0; i < grid.RowDefinitions().Size(); ++i) {
            if (grid.RowDefinitions().GetAt(i).MaxHeight() == kRowTag) {
                target = static_cast<int>(i);  // Left by an earlier load.
                break;
            }
        }
        if (target < 0) {
            target =
                controls::Grid::GetRow(toggles) + controls::Grid::GetRowSpan(toggles);
            if (static_cast<int>(grid.RowDefinitions().Size()) < target) {
                Wh_Log(L"Unexpected row layout; nothing changed");
                RemoveTile(added);
                return;
            }
            controls::RowDefinition row;
            row.Height(xaml::GridLengthHelper::Auto());
            row.MaxHeight(kRowTag);
            grid.RowDefinitions().InsertAt(static_cast<uint32_t>(target), row);
            for (auto const& child : grid.Children()) {
                auto element = child.try_as<xaml::FrameworkElement>();
                if (!element) {
                    continue;
                }
                int start = controls::Grid::GetRow(element);
                int span = controls::Grid::GetRowSpan(element);
                if (start >= target) {
                    controls::Grid::SetRow(element, start + 1);
                } else if (start + span > target) {
                    controls::Grid::SetRowSpan(element, span + 1);
                }
            }
        }
        // Move the divider below our row, so the button sits with the native tiles.
        auto lined = FindElement(toggles, [](xaml::FrameworkElement const& element) {
            auto candidate = element.try_as<controls::Grid>();
            return candidate && candidate.BorderThickness().Bottom > 0;
        }).try_as<controls::Grid>();
        if (lined) {
            auto thickness = lined.BorderThickness();
            added.divider = lined;
            added.dividerThickness = thickness;
            tile.BorderBrush(lined.BorderBrush());
            tile.BorderThickness(xaml::Thickness{0, 0, 0, thickness.Bottom});
            thickness.Bottom = 0;
            lined.BorderThickness(thickness);
        }
        if (!added.divider) {
            Wh_Log(L"Divider not found; the button stays below it");
        }
        controls::Grid::SetRow(tile, target);
        controls::Grid::SetColumnSpan(
            tile, std::max(1, static_cast<int>(grid.ColumnDefinitions().Size())));
        grid.Children().Append(tile);
        added_ = std::move(added);
        Wh_Log(L"Meeting button added in row %d (%.0f x %.0f, left %.0f)", target,
               width, height, left);
    }

    // Puts the button among the native tiles. If ShellHost dies right after this
    // several times in a row, the separate row is used instead.
    enum class ListResult { Added, Later, Refused };
    ListResult ApplyToNativeList(xaml::FrameworkElement const& toggles,
                           xaml::FrameworkElement const& native, double width,
                           double height) {
        const int tries = Wh_GetIntValue(kTriesKey, 0);
        if (tries >= 2) {
            Dbg(L"list skipped, tries " + std::to_wstring(tries));
            return ListResult::Refused;
        }
        auto view = FindElement(toggles, [](xaml::FrameworkElement const& element) {
            return element.Name() == L"RootGridView";
        }).try_as<controls::GridView>();
        if (!view || !view.ItemsSource()) {
            Dbg(L"no RootGridView or source");
            return ListResult::Later;
        }
        auto source = view.ItemsSource();
        Dbg(L"source " + std::wstring(winrt::get_class_name(source)) + L" items " +
            std::to_wstring(view.Items().Size()) + L" panel " +
            (view.ItemsPanelRoot() ? std::wstring(winrt::get_class_name(view.ItemsPanelRoot())) : L"-"));
        AddedTile added;
        added.original = source.try_as<Items>();
        auto first = view.ContainerFromIndex(0).try_as<controls::GridViewItem>();
        if (!added.original) {
            return ListResult::Refused;
        }
        if (first && first.ActualWidth() <= 0) {
            view.UpdateLayout();
        }
        // Right after sign-in the native tiles may not be drawn yet, so there is no size
        // to copy; the next focus event tries again.
        if (!first || !native || first.ActualWidth() <= 0 || native.ActualWidth() <= 0) {
            Dbg(std::wstring(L"list ") + (added.original ? L"ok" : L"NO") + L" container " + (first ? L"ok" : L"NO") + L", waiting for size");
            return ListResult::Later;
        }
        auto offset = native.TransformToVisual(first).TransformPoint({0, 0});
        Dbg(L"cell " + std::to_wstring(first.ActualWidth()) + L"x" + std::to_wstring(first.ActualHeight()) +
            L" offset " + std::to_wstring(offset.X) + L"," + std::to_wstring(offset.Y));
        auto tile = MakeTile(added, 0, width, height);
        auto content = tile.Child().as<xaml::FrameworkElement>();
        tile.Child(nullptr);
        content.Margin(xaml::Thickness{offset.X, offset.Y, 0, 0});
        content.VerticalAlignment(xaml::VerticalAlignment::Top);
        controls::GridViewItem item;
        item.Style(first.Style());
        item.Margin(first.Margin());
        item.Padding(xaml::Thickness{0, 0, 0, 0});
        item.MinWidth(0);
        item.MinHeight(0);
        item.Width(first.ActualWidth());
        item.Height(first.ActualHeight());
        item.HorizontalContentAlignment(xaml::HorizontalAlignment::Left);
        item.VerticalContentAlignment(xaml::VerticalAlignment::Top);
        item.IsTabStop(first.IsTabStop());
        item.CanDrag(false);  // The panel's own drag code crashes on a foreign item.
        // Covers the whole cell and takes the mouse, see WatchPointer.
        controls::Border surface;
        surface.Width(first.ActualWidth());
        surface.Height(first.ActualHeight());
        surface.Background(media::SolidColorBrush(winrt::Windows::UI::Color{0, 0, 0, 0}));
        surface.Child(content);
        item.Content(surface);
        automation::AutomationProperties::SetName(item, g_settings.title);
        Wh_SetIntValue(kTriesKey, tries + 1);
        // The copy of the list lives in this DLL and XAML may release it late, so the
        // DLL stays in memory until ShellHost restarts.
        HMODULE self = nullptr;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                               GET_MODULE_HANDLE_EX_FLAG_PIN,
                           reinterpret_cast<LPCWSTR>(&LaunchProgram), &self);
        auto original = added.original;
        auto mirror = winrt::single_threaded_observable_vector<IInspectable>(
            WithOurItem(original, item));
        try {
            view.ItemsSource(mirror);
        } catch (winrt::hresult_error const& error) {
            Dbg(L"mirror refused " + std::to_wstring(static_cast<unsigned>(error.code())));
            view.ItemsSource(original);
            if (added.button) {
                added.button.Click(added.clickToken);
            }
            return ListResult::Refused;
        }
        // The button only shows itself; it keeps working from the keyboard.
        auto button = added.button;
        button.IsHitTestVisible(false);
        WatchPointer(surface, item, view, mirror);
        added.enterToken = item.PointerEntered([button](auto const&, auto const&) {
            xaml::VisualStateManager::GoToState(button, L"PointerOver", true);
        });
        added.leaveToken = item.PointerExited([button](auto const&, auto const&) {
            xaml::VisualStateManager::GoToState(button, L"Normal", true);
        });
        // Changing the list drops the focus to the page dots, which can turn the page.
        view.Dispatcher().RunAsync(
            winrt::Windows::UI::Core::CoreDispatcherPriority::Low, [view] {
                auto start = view.ContainerFromIndex(0).try_as<controls::GridViewItem>();
                if (!start) {
                    return;
                }
                view.ScrollIntoView(view.Items().GetAt(0));
                auto target = xaml::Input::FocusManager::FindFirstFocusableElement(start)
                                  .try_as<controls::Control>();
                if (target) {
                    target.Focus(xaml::FocusState::Programmatic);
                }
            });
        added.item = item;
        added.listView = view;
        added.mirror = mirror;
        added.syncing = std::make_shared<bool>(false);
        auto syncing = added.syncing;
        // Tiles added, removed or moved by Windows itself.
        added.changeToken = original.VectorChanged([=](auto const&, auto const&) {
            if (!*syncing) {
                SavePosition(mirror, item);
                mirror.ReplaceAll(WithOurItem(original, item));
            }
        });
        added.dragToken = view.DragItemsCompleted([=](auto const&, auto const&) {
            *syncing = true;
            try {
                SavePosition(mirror, item);
                PushOrder(mirror, original, item);
            } catch (winrt::hresult_error const& error) {
                Dbg(L"order failed " + std::to_wstring(static_cast<unsigned>(error.code())));
            }
            *syncing = false;
        });
        added_ = std::move(added);
        Dbg(L"inserted; can drag " + std::to_wstring(view.CanDragItems()) + L" reorder " +
            std::to_wstring(view.CanReorderItems()) + L" drop " +
            std::to_wstring(view.AllowDrop()) + L" items " +
            std::to_wstring(view.Items().Size()));
        return ListResult::Added;
    }

    static bool PressPageArrow(controls::GridView const& view, bool previous) {
        const std::wstring_view name = previous ? L"PreviousPageButton" : L"NextPageButton";
        xaml::DependencyObject root = view;
        for (int i = 0; i < 3 && root; ++i) {
            root = media::VisualTreeHelper::GetParent(root);
            auto arrow = root ? FindElement(root, [&](xaml::FrameworkElement const& element) {
                return element.Name() == name;
            }) : nullptr;
            if (!arrow) {
                continue;
            }
            auto peer = automation::Peers::FrameworkElementAutomationPeer::CreatePeerForElement(arrow);
            auto press = peer ? peer.GetPattern(automation::Peers::PatternInterface::Invoke)
                                    .try_as<automation::Provider::IInvokeProvider>()
                              : nullptr;
            if (!press || !peer.IsEnabled()) {
                return false;
            }
            press.Invoke();
            return true;
        }
        return false;
    }

    // Click opens the program; dragging moves the button to another cell. Windows does
    // not start its own drag for this item, so it is followed here.
    static void WatchPointer(controls::Border const& surface,
                             controls::GridViewItem const& item,
                             controls::GridView const& view, Items const& mirror) {
        struct Drag {
            bool down = false;
            bool moving = false;
            winrt::Windows::Foundation::Point start{};
            double startOffset = 0;
            ULONGLONG turned = 0;
            winrt::Windows::Foundation::Point last{};
            controls::ScrollViewer pages{nullptr};
            media::TranslateTransform shift;
        };
        auto drag = std::make_shared<Drag>();
        auto offset = [drag] { return drag->pages ? drag->pages.VerticalOffset() : 0.0; };
        // Keeps the button under the pointer, also while the page is sliding.
        auto follow = [drag, offset] {
            drag->shift.X(drag->last.X);
            drag->shift.Y(drag->last.Y + offset() - drag->startOffset);
        };
        item.RenderTransform(drag->shift);
        auto weakItem = winrt::make_weak(item);
        auto stop = [drag, weakItem] {
            drag->down = drag->moving = false;
            drag->shift.X(0);
            drag->shift.Y(0);
            if (auto owner = weakItem.get()) {
                controls::Canvas::SetZIndex(owner, 0);
                owner.Opacity(1);
            }
        };
        surface.PointerPressed([=](IInspectable const& sender,
                                   xaml::Input::PointerRoutedEventArgs const& e) {
            auto point = e.GetCurrentPoint(view);
            if (point.Properties().IsRightButtonPressed()) {
                return;
            }
            e.Handled(true);
            drag->down = sender.as<xaml::UIElement>().CapturePointer(e.Pointer());
            drag->start = point.Position();
            if (!drag->pages) {
                auto found = FindElement(view, [](xaml::FrameworkElement const& element) {
                    return element.try_as<controls::ScrollViewer>() != nullptr;
                });
                drag->pages = found ? found.as<controls::ScrollViewer>() : nullptr;
                if (drag->pages) {
                    std::weak_ptr<Drag> weak = drag;
                    drag->pages.ViewChanged([weak](auto const&, auto const&) {
                        auto d = weak.lock();
                        if (d && d->moving) {
                            d->shift.X(d->last.X);
                            d->shift.Y(d->last.Y + d->pages.VerticalOffset() - d->startOffset);
                        }
                    });
                }
            }
            drag->startOffset = offset();
            drag->turned = 0;
            Dbg(L"press offset " + std::to_wstring(offset()));
        });
        surface.PointerMoved([=](auto const&, xaml::Input::PointerRoutedEventArgs const& e) {
            if (!drag->down) {
                return;
            }
            e.Handled(true);
            auto at = e.GetCurrentPoint(view).Position();
            const double dx = at.X - drag->start.X, dy = at.Y - drag->start.Y;
            if (!drag->moving && dx * dx + dy * dy > 64) {
                drag->moving = true;
                if (auto owner = weakItem.get()) {
                    controls::Canvas::SetZIndex(owner, 100);
                    owner.Opacity(0.85);
                }
            }
            if (drag->moving) {
                // Leaving the tiles upwards or downwards turns the page, with the panel's
                // own arrows: it undoes a scroll that does not come from them.
                const bool above = at.Y < 0, below = at.Y > view.ActualHeight();
                const ULONGLONG now = GetTickCount64();
                if ((above || below) && now - drag->turned > 1200) {
                    drag->turned = now;
                    const bool ok = PressPageArrow(view, above);
                    Dbg(std::wstring(L"turn ") + (above ? L"up" : L"down") +
                        (ok ? L" ok" : L" no"));
                }
                drag->last = {static_cast<float>(dx), static_cast<float>(dy)};
                follow();
            }
        });
        surface.PointerReleased([=](IInspectable const& sender,
                                    xaml::Input::PointerRoutedEventArgs const& e) {
            if (!drag->down) {
                return;
            }
            e.Handled(true);
            const bool moved = drag->moving;
            auto at = e.GetCurrentPoint(view).Position();
            stop();
            sender.as<xaml::UIElement>().ReleasePointerCapture(e.Pointer());
            if (!moved) {
                LaunchProgram();
                return;
            }
            // The nearest cell, measured after our own shift was undone.
            int best = -1;
            double bestDistance = 0;
            for (uint32_t i = 0; i < mirror.Size(); ++i) {
                auto cell = view.ContainerFromIndex(static_cast<int>(i))
                                .try_as<xaml::FrameworkElement>();
                if (!cell || cell.ActualWidth() <= 0) {
                    continue;
                }
                auto center = cell.TransformToVisual(view).TransformPoint(
                    {static_cast<float>(cell.ActualWidth() / 2),
                     static_cast<float>(cell.ActualHeight() / 2)});
                const double distance = std::hypot(center.X - at.X, center.Y - at.Y);
                if (best < 0 || distance < bestDistance) {
                    best = static_cast<int>(i);
                    bestDistance = distance;
                }
            }
            uint32_t now = 0;
            auto owner = weakItem.get();
            // Dropped outside without the page having turned: the neighbouring page.
            if (owner && mirror.IndexOf(owner, now) && std::abs(offset() - drag->startOffset) < 1) {
                const int page = static_cast<int>(now) / kTilesPerPage;
                if (at.Y < 0 && page > 0) {
                    best = page * kTilesPerPage - 1;
                } else if (at.Y > view.ActualHeight() &&
                           (page + 1) * kTilesPerPage < static_cast<int>(mirror.Size())) {
                    best = (page + 1) * kTilesPerPage;
                }
            }
            Dbg(L"drop y " + std::to_wstring(at.Y) + L" offset " + std::to_wstring(offset()) +
                L" from " + std::to_wstring(now) + L" to " + std::to_wstring(best));
            if (best < 0 || !owner || !mirror.IndexOf(owner, now) ||
                static_cast<int>(now) == best) {
                return;
            }
            // Not from inside the item's own event. The DLL is pinned, so this is safe.
            view.Dispatcher().RunAsync(
                winrt::Windows::UI::Core::CoreDispatcherPriority::Normal, [=] {
                    uint32_t from = 0;
                    if (mirror.IndexOf(owner, from)) {
                        mirror.RemoveAt(from);
                        mirror.InsertAt(
                            std::min<uint32_t>(static_cast<uint32_t>(best), mirror.Size()),
                            owner);
                        SavePosition(mirror, owner);
                    }
                });
        });
        surface.PointerCaptureLost([=](auto const&, auto const&) { stop(); });
    }

    static controls::Border MakeTile(AddedTile& added, double left, double width,
                                         double height) {
        controls::FontIcon icon;
        icon.FontFamily(media::FontFamily(L"Segoe Fluent Icons"));
        icon.Glyph(kGlyph);
        icon.FontSize(kIconSize);

        controls::Button button;
        button.Width(width);
        button.Height(height);
        button.Padding(xaml::Thickness{0, 0, 0, 0});
        button.Content(icon);
        automation::AutomationProperties::SetName(button, g_settings.title);
        added.button = button;
        added.clickToken = button.Click([](winrt::Windows::Foundation::IInspectable const&,
                        xaml::RoutedEventArgs const&) { LaunchProgram(); });

        controls::TextBlock label;
        label.Text(g_settings.title);
        label.FontSize(12);
        label.Margin(xaml::Thickness{0, 8, 0, 0});
        label.HorizontalAlignment(xaml::HorizontalAlignment::Center);
        label.TextTrimming(xaml::TextTrimming::CharacterEllipsis);

        controls::StackPanel tile;
        tile.Width(width);
        tile.HorizontalAlignment(xaml::HorizontalAlignment::Left);
        tile.Margin(xaml::Thickness{left, 1, 0, 21});
        tile.Children().Append(button);
        tile.Children().Append(label);
        controls::Border row;
        row.Name(kTileName);
        row.Child(tile);
        return row;
    }

    winrt::weak_ref<xaml::FrameworkElement> view_;
    CoreDispatcher dispatcher_{nullptr};
    std::optional<AddedTile> added_;
};

[[clang::no_destroy]] std::optional<
    std::vector<std::unique_ptr<QuickSettingsViewHook>>>
    g_views{std::in_place};

bool DispatchCleanup(CoreDispatcher const& dispatcher, std::function<void()> action) {
    if (!dispatcher) {
        return false;
    }
    try {
        if (dispatcher.HasThreadAccess()) {
            action();
            return true;
        }

        auto cleaned = std::make_shared<std::atomic<bool>>(false);
        auto operation = dispatcher.RunAsync(
            winrt::Windows::UI::Core::CoreDispatcherPriority::High,
            [action = std::move(action), cleaned] {
                try {
                    action();
                    *cleaned = true;
                } catch (winrt::hresult_error const& error) {
                    Wh_Log(L"Quick Settings UI cleanup failed: 0x%08X",
                           static_cast<unsigned>(error.code()));
                }
            });
        while (operation.Status() == winrt::Windows::Foundation::AsyncStatus::Started) {
            Sleep(1);
        }
        return operation.Status() ==
                   winrt::Windows::Foundation::AsyncStatus::Completed &&
               cleaned->load();
    } catch (winrt::hresult_error const& error) {
        Wh_Log(L"Quick Settings UI dispatcher failed: 0x%08X",
               static_cast<unsigned>(error.code()));
        return false;
    }
}

void DiscoverView(void* object) {
    xaml::FrameworkElement view{nullptr};
    auto unknown = static_cast<::IUnknown*>(object);
    HRESULT hr = unknown->QueryInterface(winrt::guid_of<xaml::FrameworkElement>(),
                                         winrt::put_abi(view));
    if (FAILED(hr) || !view) {
        Wh_Log(L"Quick Settings view query failed: 0x%08X",
               static_cast<unsigned>(hr));
        return;
    }

    std::lock_guard lock(g_viewsMutex);
    if (g_stopping) {
        return;
    }

    for (auto it = g_views->begin(); it != g_views->end();) {
        auto existingView = (*it)->View();
        if (!existingView) {
            (*it)->Restore();
            it = g_views->erase(it);
            continue;
        }
        if (existingView == view) {
            (*it)->Attach();
            return;
        }
        ++it;
    }

    auto state = std::make_unique<QuickSettingsViewHook>(view);
    if (state->Attach()) {
        g_views->push_back(std::move(state));
    }
}

int WINAPI ViewGotFocusHook(void* object, void* args) {
    int result = g_viewGotFocusOriginal(object, args);
    if (g_stopping || g_inViewGotFocus) {
        return result;
    }

    g_inViewGotFocus = true;
    try {
        DiscoverView(object);
    } catch (winrt::hresult_error const& error) {
        Wh_Log(L"Quick Settings discovery failed: 0x%08X",
               static_cast<unsigned>(error.code()));
    } catch (...) {
        Wh_Log(L"Quick Settings discovery failed with an unexpected error");
    }
    g_inViewGotFocus = false;
    return result;
}

bool HookControlCenter(HMODULE module, bool applyNow) {
    std::lock_guard installLock(g_hookInstallMutex);
    if (g_stopping) {
        return false;
    }

    int expected = 0;
    if (!g_controlCenterHookState.compare_exchange_strong(expected, 1)) {
        return expected == 2;
    }

    WindhawkUtils::SYMBOL_HOOK controlCenterDllHooks[] = {
        {{LR"(public: virtual int __cdecl winrt::impl::produce<struct winrt::ControlCenter::implementation::ControlCenterView,struct winrt::Windows::UI::Xaml::Controls::IControlOverrides>::OnGotFocus(void *))"},
         &g_viewGotFocusOriginal, ViewGotFocusHook},
    };

    bool success = WindhawkUtils::HookSymbols(
        module, controlCenterDllHooks, ARRAYSIZE(controlCenterDllHooks));
    if (success && applyNow) {
        success = Wh_ApplyHookOperations();
    }

    g_controlCenterHookState = success ? 2 : 3;
    Wh_Log(L"ControlCenter hook %s", success ? L"installed" : L"failed");
    return success;
}

HMODULE WINAPI LoadLibraryExHook(LPCWSTR path, HANDLE file, DWORD flags) {
    HMODULE result = g_loadLibraryExOriginal(path, file, flags);
    if (result && !g_stopping &&
        !(flags & (LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_DATAFILE_EXCLUSIVE |
                   LOAD_LIBRARY_AS_IMAGE_RESOURCE)) &&
        result == GetModuleHandleW(L"ControlCenter.dll")) {
        HookControlCenter(result, true);
    }
    return result;
}

bool InitializeHook() {
    if (HMODULE module = GetModuleHandleW(L"ControlCenter.dll")) {
        return HookControlCenter(module, false);
    }

    HMODULE kernelBase = GetModuleHandleW(L"kernelbase.dll");
    auto loadLibraryEx =
        kernelBase ? reinterpret_cast<LoadLibraryExFn>(
                         GetProcAddress(kernelBase, "LoadLibraryExW"))
                   : nullptr;
    if (!loadLibraryEx ||
        !WindhawkUtils::SetFunctionHook(loadLibraryEx, LoadLibraryExHook,
                                        &g_loadLibraryExOriginal)) {
        Wh_Log(L"Unable to monitor ControlCenter.dll loading");
        return false;
    }

    if (HMODULE module = GetModuleHandleW(L"ControlCenter.dll")) {
        return HookControlCenter(module, false);
    }

    Wh_Log(L"Waiting for ControlCenter.dll");
    return true;
}

}  // namespace

BOOL Wh_ModInit() {
    g_stopping = false;
    g_controlCenterHookState = 0;
    LoadSettings();
    return InitializeHook() ? TRUE : FALSE;
}

void Wh_ModAfterInit() {
    if (!g_stopping) {
        if (HMODULE module = GetModuleHandleW(L"ControlCenter.dll")) {
            HookControlCenter(module, true);
        }
    }
}

BOOL Wh_ModSettingsChanged(BOOL* bReload) {
    // Reloading runs the normal uninit path, which restores the native tile.
    *bReload = TRUE;
    return TRUE;
}

void Wh_ModBeforeUninit() {
    g_stopping = true;
    // Let a symbol installation on another thread finish while hooks can
    // still be set. Windhawk removes all hooks after this returns.
    std::lock_guard installLock(g_hookInstallMutex);
}

void Wh_ModUninit() {
    std::vector<std::unique_ptr<QuickSettingsViewHook>> views;
    {
        std::lock_guard lock(g_viewsMutex);
        views.swap(*g_views);
        g_views.reset();
    }

    for (auto& view : views) {
        auto state = view.get();
        if (!DispatchCleanup(view->Dispatcher(), [state] { state->Restore(); })) {
            Wh_Log(L"Quick Settings UI thread is shutting down; tile restore could not run");
        }
    }
}