using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using TMPro;
using TraderModding.Config;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TraderModding
{
    // One part that is about to be ripped off something
    internal class PlannedDetach
    {
        public Item item;
        public bool equipped;
        public string weaponName = "";
        // Checkbox in the window
        public bool wanted = true;
        // Everywhere else a part like this could come from, best first
        public List<PlannedDetach> sources = new List<PlannedDetach>();

        public void TakeFrom(PlannedDetach source)
        {
            item = source.item;
            equipped = source.equipped;
            weaponName = source.weaponName;
        }

        // This one, then one for every other gun that has the part and isn't losing it already
        public List<PlannedDetach> Choices(List<PlannedDetach> plan)
        {
            List<PlannedDetach> choices = new List<PlannedDetach> { this };
            HashSet<string> roots = new HashSet<string> { Root.Id };
            foreach (PlannedDetach source in sources)
                if (!plan.Any(planned => planned.item.Id == source.item.Id) && roots.Add(source.Root.Id))
                    choices.Add(source);
            return choices;
        }

        // The gun (or loose part, helmet...) the item is on
        public Item Root
        {
            get
            {
                Item root = item;
                while (root.CurrentAddress?.Container is Slot slot && slot.ParentItem != null && !slot.ParentItem.IsContainer)
                    root = slot.ParentItem;
                return root;
            }
        }
    }

    // "Detach mods in use" confirmation: the game's own yes / no window with a list of the guns that lose parts.
    // One row per gun, or whatever else the parts sit on: how it looks in the stash with those parts outlined -> the parts themselves.
    // Guns and parts can be unticked, and parts that sit on several guns can be taken from another one. Equipped parts that stay where they are get their own section at the bottom.
    internal static class DetachWindow
    {
        const float WindowWidth = 980f;
        const float MaxListHeight = 640f;
        const float ListPadding = 4f;       // the list cuts off everything outside of it, borders right at the edge too
        const float ListWidth = WindowWidth - 64f - 14f - ListPadding;      // window padding, scrollbar
        const float PictureWidth = 430f;
        const float MaxPictureHeight = 215f;
        const float MaxLooseHeight = 120f;      // things that aren't guns
        const float IndicatorWidth = 32f;
        // Biggest one where the parts fit next to the gun
        static readonly float[] partCells = { 84f, 72f, 62f, 54f };
        static readonly Color equippedColor = new Color(1f, 0.58f, 0.16f, 1f);

        class Row
        {
            public string key;
            public GameObject go;
            // Brings it in line with the checkboxes
            public readonly List<Action<HashSet<string>>> refreshers = new List<Action<HashSet<string>>>();
        }

        static readonly List<Row> rows = new List<Row>();
        static readonly List<GameObject> lines = new List<GameObject>();
        static Action<HashSet<string>> refreshWindow;
        static List<PlannedDetach> plan;
        static ScrollRect listScroll;
        static LayoutElement listLayout;
        static GameObject choiceList;
        static bool explainBlue;

        // The wheel scrolls the list then, not the zoom
        public static bool IsOpen { get; private set; }

        // Yes = detach everything in the plan that's still wanted. equipped = parts that won't be touched, only shown.
        public static Task<bool> Ask(List<PlannedDetach> toDetach, List<PlannedDetach> equipped)
        {
            var answer = new TaskCompletionSource<bool>();
            ItemUiContext context = ItemUiContext.Instance;
            MessageWindow window = context != null ? context._messageWindow : null;
            if (window == null)
            {
                // Can't ask, so don't touch anything
                ModLog.Error("[TraderModding] No window to confirm detaching with, turn off \"Ask before detaching\" to detach anyway");
                answer.SetResult(false);
                return answer.Task;
            }

            plan = toDetach;
            Forget();
            explainBlue = false;

            DialogWindowContext dialog = context.ShowMessageWindow(Message(WantedIds()), new Action(() => answer.TrySetResult(true)),
                new Action(() => answer.TrySetResult(false)), Title(), 0f, true, TextAlignmentOptions.Center);

            RectTransform windowRect = window.WindowTransform;
            float originalWidth = windowRect.sizeDelta.x;
            GameObject list = null;

            void Cleanup()
            {
                if (!IsOpen) return;
                IsOpen = false;
                CloseChoices();
                if (list != null)
                    GameObject.Destroy(list);
                if (windowRect != null)
                    windowRect.sizeDelta = new Vector2(originalWidth, windowRect.sizeDelta.y);
                // The game uses the same window for everything else
                if (window.AcceptButton != null)
                    window.AcceptButton.Interactable = true;
                Forget();
                context.Tooltip?.Close();
            }

            IsOpen = true;
            dialog.OnClose += new Action(async () =>
            {
                Cleanup();
                // Closed without an answer (f.e. another window took over). The answer handlers may still run after this one.
                await Task.Yield();
                answer.TrySetResult(false);
            });

            try
            {
                windowRect.sizeDelta = new Vector2(WindowWidth, windowRect.sizeDelta.y);
                list = BuildList(window, windowRect, equipped);
                refreshWindow = wantedIds =>
                {
                    window._message.text = Message(wantedIds);
                    window.Caption.text = Title();
                    window.AcceptButton.Interactable = wantedIds.Count > 0;
                };
            }
            catch (Exception e)
            {
                // Still a working yes / no window without the list
                ModLog.Error("[TraderModding] Detach list failed: " + e);
            }
            return answer.Task;
        }

        static void Forget()
        {
            rows.Clear();
            lines.Clear();
            refreshWindow = null;
            listScroll = null;
            listLayout = null;
        }

        static HashSet<string> WantedIds() => new HashSet<string>(plan.Where(planned => planned.wanted).Select(planned => planned.item.Id));

        static string Title()
        {
            int count = plan.Count(planned => planned.wanted);
            return "DETACH " + count + (count == 1 ? " PART" : " PARTS");
        }

        static string Message(HashSet<string> wantedIds)
        {
            string text = "The " + TraderModdingUtils.ColorText("outlined", ColorUtility.ToHtmlStringRGB(TraderModdingConfig.ColorAttached.Value)) +
                (wantedIds.Count == 1 ? " part comes off and goes to your stash." : " parts come off and go to your stash.");
            // Stays once it was there, or the list would jump up and down with the checkboxes
            explainBlue |= ComesAlong(plan, wantedIds).Count > 0;
            if (explainBlue)
                text += "\n<size=85%>" + TraderModdingUtils.ColorText("Blue outline", ColorUtility.ToHtmlStringRGB(GunPicture.comesAlongColor)) +
                    ": attached to those, comes along.</size>";
            return text;
        }

        static void Toggle(IEnumerable<PlannedDetach> parts, bool wanted)
        {
            foreach (PlannedDetach planned in parts)
                planned.wanted = wanted;
            Singleton<GUISounds>.Instance?.PlayUISound(EUISoundType.MenuCheckBox);
            Refresh();
        }

        static void Refresh()
        {
            HashSet<string> wantedIds = WantedIds();
            foreach (var refresh in rows.SelectMany(row => row.refreshers).ToList())
                refresh(wantedIds);
            refreshWindow?.Invoke(wantedIds);
        }

        static GameObject BuildList(MessageWindow window, RectTransform windowRect, List<PlannedDetach> equipped)
        {
            GameObject list = TraderModdingUtils.NewUIImage("DetachList");
            list.transform.SetParent(windowRect, false);
            list.transform.SetSiblingIndex(window._message.transform.GetSiblingIndex() + 1);
            // Barely visible, but catches the mouse wheel between the tiles
            list.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            list.AddComponent<RectMask2D>();
            listLayout = list.AddComponent<LayoutElement>();

            GameObject content = TraderModdingUtils.NewUIObject("Content");
            content.transform.SetParent(list.transform, false);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = Vector2.one;
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = new Vector2(-14f, 0f);      // scrollbar
            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.spacing = 10f;
            contentLayout.padding = new RectOffset((int)ListPadding, 0, 0, 0);
            contentLayout.childControlWidth = contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            TextMeshProUGUI font = window._message;
            PlaceRows(content.transform, font);
            if (equipped.Count > 0)
            {
                if (content.transform.childCount > 0)
                    AddLine(content.transform);
                TextMeshProUGUI title = AddText(content.transform, font, 18f, TextAlignmentOptions.MidlineLeft);
                title.text = TraderModdingUtils.ColorText("Equipped, stays on", ColorUtility.ToHtmlStringRGB(equippedColor));
                HashSet<string> ids = new HashSet<string>(equipped.Select(planned => planned.item.Id));
                bool first = true;
                foreach (List<PlannedDetach> onOne in ByRoot(equipped))
                {
                    if (!first) AddLine(content.transform);
                    first = false;
                    AddRow(content.transform, onOne, ids, true, font);
                }
            }

            // Only as high as needed, scrolls from there on
            list.GetComponent<RectTransform>().sizeDelta = new Vector2(WindowWidth - 64f, 100f);
            listScroll = AddScrolling(list, contentRect);
            FitList();
            listScroll.verticalNormalizedPosition = 1f;
            return list;
        }

        // Doesn't get smaller again, so the window stays where it is when parts move around
        static void FitList()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(listScroll.content);
            listLayout.minHeight = listLayout.preferredHeight = Mathf.Max(listLayout.minHeight, Mathf.Min(listScroll.content.rect.height, MaxListHeight));
        }

        static ScrollRect AddScrolling(GameObject viewport, RectTransform content)
        {
            ScrollRect scroll = viewport.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport.GetComponent<RectTransform>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 80f;
            scroll.verticalScrollbar = AddScrollbar(viewport.transform);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }

        // Guns first, then anything else that has parts on it
        static IEnumerable<List<PlannedDetach>> ByRoot(List<PlannedDetach> parts)
        {
            return parts.GroupBy(planned => planned.Root.Id).Select(group => group.ToList()).OrderBy(group => !(group[0].Root is Weapon));
        }

        // One row for everything that loses parts, at the top of the list. Rows where nothing changed are kept.
        static void PlaceRows(Transform content, TextMeshProUGUI font)
        {
            List<Row> old = rows.ToList();
            rows.Clear();
            foreach (GameObject line in lines)
                Remove(line);
            lines.Clear();

            HashSet<string> ids = new HashSet<string>(plan.Select(planned => planned.item.Id));
            int index = 0;
            foreach (List<PlannedDetach> onOne in ByRoot(plan))
            {
                if (index > 0)
                {
                    GameObject line = AddLine(content);
                    line.transform.SetSiblingIndex(index++);
                    lines.Add(line);
                }
                string key = onOne[0].Root.Id + string.Concat(onOne.Select(planned => "," + planned.item.Id + ":" + planned.Choices(plan).Count));
                Row row = old.Find(existing => existing.key == key);
                if (row != null)
                    old.Remove(row);
                else
                {
                    row = AddRow(content, onOne, ids, false, font);
                    row.key = key;
                }
                row.go.transform.SetSiblingIndex(index++);
                rows.Add(row);
            }
            foreach (Row row in old)
                Remove(row.go);

            // Destroyed at the end of the frame, but shouldn't take up space until then
            void Remove(GameObject go)
            {
                go.SetActive(false);
                GameObject.Destroy(go);
            }
        }

        // Take a part from somewhere else
        static void Pick(PlannedDetach planned, PlannedDetach source, TextMeshProUGUI font)
        {
            CloseChoices();
            Singleton<GUISounds>.Instance?.PlayUISound(EUISoundType.MenuCheckBox);
            planned.wanted = true;
            if (source != planned)
            {
                planned.TakeFrom(source);
                PlaceRows(listScroll.content, font);
                FitList();
            }
            Refresh();

            // It may have moved to a row that's out of sight
            Row row = rows.Find(existing => existing.key.StartsWith(planned.Root.Id));
            RectTransform rect = row.go.GetComponent<RectTransform>(), content = listScroll.content;
            float top = -(rect.localPosition.y + rect.rect.yMax), height = listLayout.minHeight;
            float position = Mathf.Clamp(content.anchoredPosition.y, top + rect.rect.height - height, top);
            position = Mathf.Clamp(position, 0f, Mathf.Max(0f, content.rect.height - height));
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, position);
        }

        // Little list of everything that has the part, next to its tag
        static void ShowChoices(PlannedDetach planned, RectTransform tag, TextMeshProUGUI font)
        {
            const float Width = 400f, PictureSize = 210f, EntryHeight = 88f, Gap = 4f;
            const int MostShown = 4;
            CloseChoices();
            RectTransform window = listScroll.transform.parent.GetComponent<RectTransform>();

            // Covers the whole window, clicking anywhere else closes the list
            choiceList = TraderModdingUtils.NewUIImage("Choices");
            choiceList.transform.SetParent(window, false);
            choiceList.transform.SetAsLastSibling();
            choiceList.AddComponent<LayoutElement>().ignoreLayout = true;
            choiceList.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
            choiceList.GetComponent<RectTransform>().pivot = window.pivot;
            Stretch(choiceList, 0f);
            choiceList.AddComponent<TextTooltip>().clicked = CloseChoices;

            List<PlannedDetach> choices = planned.Choices(plan);
            float height = Mathf.Min(choices.Count, MostShown) * (EntryHeight + Gap) + Gap + 2f;
            GameObject frame = AddFrame(choiceList.transform, "List", new Color(0.5f, 0.54f, 0.54f, 1f));
            RectTransform frameRect = frame.GetComponent<RectTransform>();
            frameRect.anchorMin = frameRect.anchorMax = window.pivot;
            frameRect.pivot = new Vector2(0f, 1f);
            frameRect.sizeDelta = new Vector2(Width, height);

            // Below the tag, or above it if there's no room
            Vector2 below = window.InverseTransformPoint(tag.TransformPoint(new Vector3(tag.rect.xMin, tag.rect.yMin, 0f)));
            Rect area = window.rect;
            float y = below.y - 3f;
            if (y - height < area.yMin + 8f)
                y = Mathf.Min(below.y + tag.rect.height + 3f + height, area.yMax - 30f);
            frameRect.anchoredPosition = new Vector2(Mathf.Min(below.x, area.xMax - Width - 12f), y);

            GameObject viewport = frame.transform.GetChild(0).gameObject;
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.AddComponent<RectMask2D>();
            GameObject content = TraderModdingUtils.NewUIObject("Content");
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = contentRect.pivot = Vector2.one;
            contentRect.sizeDelta = new Vector2(0f, choices.Count * (EntryHeight + Gap) + Gap);
            contentRect.anchoredPosition = Vector2.zero;
            float entryWidth = Width - 2f - 2f * Gap - (choices.Count > MostShown ? 8f : 0f);

            Color yellow = TraderModdingConfig.ColorAttached.Value;
            for (int i = 0; i < choices.Count; i++)
            {
                PlannedDetach choice = choices[i];
                Item root = choice.Root;
                bool isGun = root is Weapon;
                // The one it's taken from right now has a yellow border
                GameObject entry = AddFrame(content.transform, "Choice", i == 0 ? new Color(yellow.r, yellow.g, yellow.b, 0.9f) : new Color(0.32f, 0.35f, 0.35f, 0.8f));
                RectTransform rect = entry.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(Gap, -Gap - i * (EntryHeight + Gap));
                rect.sizeDelta = new Vector2(entryWidth, EntryHeight);
                Image back = entry.transform.GetChild(0).GetComponent<Image>();
                Color normal = back.color, hovered = new Color(0.16f, 0.19f, 0.2f, 1f);

                Vector2 size = PixelSize(root);
                size *= Mathf.Min((PictureSize - 12f) / size.x, (EntryHeight - 12f) / size.y);
                GameObject picture = TraderModdingUtils.NewUIImage("Picture");
                picture.transform.SetParent(back.transform, false);
                RectTransform pictureRect = picture.GetComponent<RectTransform>();
                pictureRect.anchorMin = pictureRect.anchorMax = new Vector2(0f, 0.5f);
                pictureRect.anchoredPosition = new Vector2(PictureSize / 2f, 0f);
                pictureRect.sizeDelta = size;
                HashSet<string> taken = new HashSet<string> { choice.item.Id };
                GunPicture.Attach(picture, root, size.x, taken, ComesAlong(new List<PlannedDetach> { choice }, taken), yellow);

                TextMeshProUGUI name = AddText(back.transform, font, 15f, TextAlignmentOptions.MidlineLeft);
                Stretch(name.gameObject, 4f);
                name.rectTransform.offsetMin = new Vector2(PictureSize + 4f, 4f);
                name.overflowMode = TextOverflowModes.Ellipsis;
                name.text = RootName(root, isGun) + (choice.equipped ? "\n" + EquippedNote() : "");

                TextTooltip tooltip = entry.AddComponent<TextTooltip>();
                tooltip.hovered = over => back.color = over ? hovered : normal;
                tooltip.clicked = () => Pick(planned, choice, font);
            }
            AddScrolling(viewport, contentRect);
        }

        static void CloseChoices()
        {
            if (choiceList != null) GameObject.Destroy(choiceList);
            choiceList = null;
        }

        static string RootName(Item root, bool isGun) => isGun ? Singleton<ItemFactory>.Instance.BriefItemName(root, root.ShortName.Localized()) : root.Name.Localized();
        static string EquippedNote() => "<size=75%>" + TraderModdingUtils.ColorText("equipped", ColorUtility.ToHtmlStringRGB(equippedColor)) + "</size>";

        static Scrollbar AddScrollbar(Transform parent)
        {
            GameObject track = TraderModdingUtils.NewUIImage("Scrollbar");
            track.transform.SetParent(parent, false);
            track.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.06f);
            RectTransform trackRect = track.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(1f, 0f);
            trackRect.anchorMax = Vector2.one;
            trackRect.pivot = new Vector2(1f, 0.5f);
            trackRect.sizeDelta = new Vector2(6f, 0f);
            trackRect.anchoredPosition = Vector2.zero;

            GameObject handle = TraderModdingUtils.NewUIImage("Handle");
            handle.transform.SetParent(track.transform, false);
            handle.GetComponent<Image>().color = new Color(0.6f, 0.65f, 0.66f, 0.8f);
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = Vector2.zero;

            Scrollbar scrollbar = track.AddComponent<Scrollbar>();
            scrollbar.handleRect = handleRect;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            return scrollbar;
        }

        static Row AddRow(Transform parent, List<PlannedDetach> detaching, HashSet<string> detachedIds, bool staysOn, TextMeshProUGUI font)
        {
            Item root = detaching[0].Root;
            bool isGun = root is Weapon;
            HashSet<string> comesAlong = staysOn ? noParts : ComesAlong(detaching, detachedIds);
            Color color = staysOn ? equippedColor : TraderModdingConfig.ColorAttached.Value;

            Row result = new Row();
            GameObject block = result.go = TraderModdingUtils.NewUIObject("Gun");
            block.transform.SetParent(parent, false);
            VerticalLayoutGroup blockLayout = block.AddComponent<VerticalLayoutGroup>();
            blockLayout.spacing = 6f;
            blockLayout.childControlWidth = blockLayout.childControlHeight = true;
            blockLayout.childForceExpandWidth = true;
            blockLayout.childForceExpandHeight = false;

            // Clicking anywhere on the name takes the whole gun in or out
            GameObject titleRow = TraderModdingUtils.NewUIImage("Title");
            titleRow.transform.SetParent(block.transform, false);
            titleRow.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            SetSize(titleRow, ListWidth, 24f);
            TextMeshProUGUI title = AddText(titleRow.transform, font, 18f, TextAlignmentOptions.MidlineLeft);
            Stretch(title.gameObject, 0f);
            title.enableWordWrapping = false;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.text = RootName(root, isGun);
            CheckBox gunCheck = null;
            if (!staysOn)
            {
                title.rectTransform.offsetMin = new Vector2(28f, 0f);
                gunCheck = new CheckBox(titleRow.transform, 20f, new Vector2(0f, -2f));
                titleRow.AddComponent<TextTooltip>().clicked = () => Toggle(detaching, !detaching.All(planned => planned.wanted));
                if (detaching.Any(planned => planned.equipped))
                    title.text += "   " + EquippedNote();
            }

            GameObject row = TraderModdingUtils.NewUIObject("Row");
            row.transform.SetParent(block.transform, false);
            HorizontalLayoutGroup rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            rowLayout.childControlWidth = rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = rowLayout.childForceExpandHeight = false;

            // The gun, same proportions as in the stash
            Vector2 size = PixelSize(root);
            size *= Mathf.Min((PictureWidth - 20f) / size.x, (isGun ? MaxPictureHeight : MaxLooseHeight) / size.y);
            GameObject frame = AddFrame(row.transform, "Picture", new Color(0.32f, 0.35f, 0.35f, 0.8f));
            float pictureHeight = size.y + 20f;
            SetSize(frame, PictureWidth, pictureHeight);
            GameObject picture = TraderModdingUtils.NewUIImage("Gun");
            picture.transform.SetParent(frame.transform.GetChild(0), false);
            picture.GetComponent<RectTransform>().sizeDelta = size;
            GunPicture gunPicture = GunPicture.Attach(picture, root, size.x,
                new HashSet<string>(detaching.Select(planned => planned.item.Id)), comesAlong, color);
            gunPicture.lineParent = row.transform;

            // This -> gives you these. Or doesn't.
            GameObject indicator = TraderModdingUtils.NewUIObject("Indicator");
            indicator.transform.SetParent(row.transform, false);
            SetSize(indicator, IndicatorWidth, IndicatorWidth);
            RawImage indicatorImage = indicator.AddComponent<RawImage>();
            indicatorImage.texture = staysOn ? Icons.Lock : Icons.Arrow;
            indicatorImage.color = new Color(color.r, color.g, color.b, 1f);
            indicatorImage.raycastTarget = false;
            if (!staysOn)
            {
                Image gunImage = picture.GetComponent<Image>();
                result.refreshers.Add(wantedIds =>
                {
                    int wanted = detaching.Count(planned => planned.wanted);
                    gunCheck.Set(wanted > 0, wanted < detaching.Count);
                    title.alpha = wanted > 0 ? 1f : 0.5f;
                    indicatorImage.color = new Color(color.r, color.g, color.b, wanted > 0 ? 1f : 0.2f);
                    gunImage.color = wanted > 0 ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f);
                    gunPicture.SetParts(new HashSet<string>(detaching.Where(planned => planned.wanted).Select(planned => planned.item.Id)), ComesAlong(detaching, wantedIds));
                });
            }

            // Its parts, packed like in the stash
            GameObject grid = TraderModdingUtils.NewUIObject("Parts");
            grid.transform.SetParent(row.transform, false);
            float gridWidth = ListWidth - PictureWidth - IndicatorWidth - 2f * rowLayout.spacing;

            // Without the parts that come off separately
            var shownParts = detaching
                .Select(planned => (planned, part: planned.item))
                .Select(entry => (entry.planned, entry.part, shown: entry.part.GetAllItems().Any(child => child.Id != entry.part.Id && detachedIds.Contains(child.Id)) ? Bare(entry.part) : entry.part))
                .OrderByDescending(entry => Area(entry.shown)).ToList();

            float cell = partCells.First(size => size == partCells[partCells.Length - 1] || FitsNextToGun(size));
            bool FitsNextToGun(float size)
            {
                int columns = Mathf.FloorToInt(gridWidth / size);
                CellPacker trial = new CellPacker(columns);
                foreach (var entry in shownParts)
                {
                    IntVec2 cellSize = entry.shown.CalculateCellSize();
                    if (cellSize.X > columns) return false;
                    trial.Place(cellSize.X, cellSize.Y);
                }
                return trial.Rows * size <= pictureHeight + 4f;
            }

            CellPacker cells = new CellPacker(Mathf.FloorToInt(gridWidth / cell));
            foreach (var (planned, part, shown) in shownParts)
            {
                GameObject tile = AddTile(grid.transform, cells, shown.CalculateCellSize(), cell);
                AddPicture(tile, shown);
                AddLabels(result, tile, planned, staysOn, detachedIds, font);

                TextTooltip tooltip = tile.AddComponent<TextTooltip>();
                tooltip.text = part.Name.Localized();
                // Hovering a part shows where on the gun it is, with a line to it
                tooltip.gunPicture = gunPicture;
                tooltip.partId = part.Id;
                if (!staysOn)
                    tooltip.clicked = () => Toggle(new[] { planned }, !planned.wanted);
            }
            SetSize(grid, gridWidth, cells.Rows * cell);
            return result;
        }

        static readonly HashSet<string> noParts = new HashSet<string>();

        // Item picture filling a tile
        static void AddPicture(GameObject tile, Item item)
        {
            Vector2 size = PixelSize(item);
            Vector2 room = tile.GetComponent<RectTransform>().sizeDelta - new Vector2(4f, 4f);
            size *= Mathf.Min(room.x / size.x, room.y / size.y);
            GameObject picture = TraderModdingUtils.NewUIImage("Picture");
            picture.transform.SetParent(tile.transform.GetChild(0), false);
            picture.GetComponent<RectTransform>().sizeDelta = size;
            GunPicture.Attach(picture, item, size.x, noParts, noParts, Color.white);
        }

        // The part something is taken along by: the closest one above it that comes off
        static string ComesWith(Item part, HashSet<string> detachedIds)
        {
            for (Item item = part; item != null; item = (item.CurrentAddress?.Container as Slot)?.ParentItem)
                if (detachedIds.Contains(item.Id))
                    return item.Id;
            return null;
        }

        // What this one takes along itself, not what goes with another part that comes off it
        static HashSet<string> ComesAlongWith(PlannedDetach planned, HashSet<string> detachedIds)
        {
            return new HashSet<string>(planned.item.GetAllItems()
                .Where(child => child is Mod && !detachedIds.Contains(child.Id) && ComesWith(child, detachedIds) == planned.item.Id)
                .Select(child => child.Id.ToString()));
        }

        static HashSet<string> ComesAlong(List<PlannedDetach> detaching, HashSet<string> detachedIds)
        {
            HashSet<string> comesAlong = new HashSet<string>();
            foreach (PlannedDetach planned in detaching.Where(planned => detachedIds.Contains(planned.item.Id)))
                foreach (Item child in planned.item.GetAllItems())
                    if (child is Mod && !detachedIds.Contains(child.Id))
                        comesAlong.Add(child.Id);
            return comesAlong;
        }

        static Item Bare(Item part)
        {
            try { return Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(false).ToString(), part.TemplateId.ToString(), null) ?? part; }
            catch (Exception) { return part; }
        }

        static int Area(Item item)
        {
            IntVec2 size = item.CalculateCellSize();
            return size.X * size.Y;
        }

        static Vector2 PixelSize(Item item)
        {
            IntVec2 size = ItemViewFactory.GetCellPixelSize(item.CalculateCellSize());
            return new Vector2(size.X, size.Y);
        }

        static GameObject AddLine(Transform parent)
        {
            GameObject line = TraderModdingUtils.NewUIImage("Line");
            line.transform.SetParent(parent, false);
            line.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.12f);
            SetSize(line, ListWidth, 1f);
            return line;
        }

        // Border image with a dark background in it (its only child)
        static GameObject AddFrame(Transform parent, string name, Color border)
        {
            GameObject frame = TraderModdingUtils.NewUIImage(name);
            frame.transform.SetParent(parent, false);
            frame.GetComponent<Image>().color = border;
            GameObject inner = TraderModdingUtils.NewUIImage("Background");
            inner.transform.SetParent(frame.transform, false);
            Stretch(inner, 1f);
            inner.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.085f, 1f);
            inner.GetComponent<Image>().raycastTarget = false;
            return frame;
        }

        static GameObject AddTile(Transform grid, CellPacker cells, IntVec2 cellSize, float cell)
        {
            Vector2Int spot = cells.Place(cellSize.X, cellSize.Y);
            GameObject tile = AddFrame(grid, "Part", new Color(0.4f, 0.43f, 0.43f, 0.8f));
            // Mods have a blueish background in the stash too
            tile.transform.GetChild(0).GetComponent<Image>().color = new Color(0.1f, 0.15f, 0.185f, 1f);
            RectTransform rect = tile.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(spot.x * cell, -spot.y * cell);
            rect.sizeDelta = new Vector2(cellSize.X * cell - 3f, cellSize.Y * cell - 3f);
            return tile;
        }

        // Name on top like in the stash, bottom right what buying one would cost instead, bottom left how many more come along with it
        static void AddLabels(Row row, GameObject tile, PlannedDetach planned, bool staysOn, HashSet<string> detachedIds, TextMeshProUGUI font)
        {
            Item part = planned.item;
            Transform inner = tile.transform.GetChild(0);
            TextMeshProUGUI name = AddText(inner, font, 10f, TextAlignmentOptions.TopRight);
            Stretch(name.gameObject, 2f);
            name.enableWordWrapping = false;
            name.overflowMode = TextOverflowModes.Truncate;
            name.color = new Color(0.8f, 0.82f, 0.82f, 1f);
            name.text = part.ShortName.Localized();

            if (staysOn)
            {
                tile.GetComponent<Image>().color = new Color(equippedColor.r, equippedColor.g, equippedColor.b, 0.7f);
                return;
            }

            if (TraderModdingConfig.ShowPriceTags.Value && TraderModdingUtils.TryGetPriceTagText(part, out string price, out Color background, false))
                AddTag(inner, font, price, background, 1f);

            // Changes when something on it gets its own tick or loses it
            GameObject more = null;
            int shownMore = 0;
            void ShowMore(HashSet<string> wantedIds)
            {
                int count = planned.wanted ? ComesAlongWith(planned, wantedIds).Count : 0;
                if (count == shownMore) return;
                shownMore = count;
                if (more != null) GameObject.Destroy(more);
                more = count > 0 ? AddTag(inner, font, "+" + count, new Color(0.3f, 0.33f, 0.34f, 1f), 0f) : null;
            }
            ShowMore(detachedIds);

            Image border = tile.GetComponent<Image>();
            Color borderColor = border.color;
            // On the tile itself, so it doesn't fade with the rest
            name.rectTransform.offsetMin = new Vector2(18f, 2f);
            CanvasGroup fade = inner.gameObject.AddComponent<CanvasGroup>();
            CheckBox check = new CheckBox(tile.transform, 15f, new Vector2(3f, -3f));
            int choices = planned.Choices(plan).Count;
            if (choices > 1)
                AddChoiceTag(tile, planned, choices, font);
            row.refreshers.Add(wantedIds =>
            {
                check.Set(planned.wanted, false);
                fade.alpha = planned.wanted ? 1f : 0.35f;
                border.color = new Color(borderColor.r, borderColor.g, borderColor.b, planned.wanted ? borderColor.a : 0.2f);
                ShowMore(wantedIds);
            });
        }

        // "There are more of these", below the checkbox. Opens the list of them.
        static void AddChoiceTag(GameObject tile, PlannedDetach planned, int count, TextMeshProUGUI font)
        {
            Color normal = new Color(0.75f, 0.78f, 0.78f, 1f), hovered = TraderModdingConfig.ColorAttached.Value;
            GameObject tag = AddFrame(tile.transform, "Choices", normal);
            Transform inner = tag.transform.GetChild(0);
            inner.GetComponent<Image>().color = new Color(0.04f, 0.05f, 0.055f, 1f);

            GameObject icon = TraderModdingUtils.NewUIObject("Icon");
            icon.transform.SetParent(inner, false);
            RawImage iconImage = icon.AddComponent<RawImage>();
            iconImage.texture = Icons.Swap;
            iconImage.color = normal;
            iconImage.raycastTarget = false;
            RectTransform iconRect = icon.GetComponent<RectTransform>();
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(1f, 0f);
            iconRect.sizeDelta = new Vector2(14f, 14f);

            TextMeshProUGUI number = AddText(inner, font, 11f, TextAlignmentOptions.Midline);
            Stretch(number.gameObject, 0f);
            number.rectTransform.offsetMin = new Vector2(15f, 0f);
            number.enableWordWrapping = false;
            number.text = count.ToString();

            RectTransform rect = tag.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(3f, -20f);
            rect.sizeDelta = new Vector2(22f + number.GetPreferredValues(number.text).x, 16f);

            TextTooltip tooltip = tag.AddComponent<TextTooltip>();
            tooltip.hovered = over => tag.GetComponent<Image>().color = iconImage.color = number.color = over ? hovered : normal;
            tooltip.clicked = () => ShowChoices(planned, rect, font);
        }

        // Small text on a background in the bottom corner, side 0 = left, 1 = right
        static GameObject AddTag(Transform parent, TextMeshProUGUI font, string text, Color background, float side)
        {
            GameObject tag = TraderModdingUtils.NewUIImage("Tag");
            tag.transform.SetParent(parent, false);
            tag.GetComponent<Image>().color = new Color(background.r, background.g, background.b, 0.85f);
            tag.GetComponent<Image>().raycastTarget = false;
            TextMeshProUGUI label = AddText(tag.transform, font, 10f, TextAlignmentOptions.Midline);
            label.enableWordWrapping = false;
            label.text = text;
            Stretch(label.gameObject, 0f);

            RectTransform rect = tag.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(side, 0f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(label.GetPreferredValues(text).x + 6f, 13f);
            return tag;
        }

        static void SetSize(GameObject go, float width, float height)
        {
            LayoutElement layout = go.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = width;
            layout.minHeight = layout.preferredHeight = height;
        }

        static TextMeshProUGUI AddText(Transform parent, TextMeshProUGUI font, float size, TextAlignmentOptions alignment)
        {
            GameObject go = TraderModdingUtils.NewUIObject("Text");
            go.transform.SetParent(parent, false);
            TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
            text.font = font.font;
            text.fontSharedMaterial = font.fontSharedMaterial;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            text.raycastTarget = false;
            return text;
        }

        static void Stretch(GameObject go, float inset)
        {
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }
    }

    // Looks like the ones above the modding screen. Only the picture, clicks go to whatever it sits on.
    internal class CheckBox
    {
        readonly Image mark;
        readonly GameObject dash;

        public CheckBox(Transform parent, float size, Vector2 position)
        {
            Toggle original = Globals.checkbox_availableOnly_toggle;
            Image box = Add(parent, "CheckBox", original != null ? original.targetGraphic as Image : null, new Color(0.75f, 0.78f, 0.78f, 1f));
            RectTransform rect = box.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(size, size);

            // Readable on top of a picture
            Image back = Add(box.transform, "Back", null, new Color(0.04f, 0.05f, 0.055f, 1f));
            Fill(back.rectTransform, 1.5f);
            mark = Add(box.transform, "Mark", original != null ? original.graphic as Image : null, Color.white);
            Fill(mark.rectTransform, mark.sprite != null ? 1f : size * 0.25f);
            Image line = Add(box.transform, "Dash", null, Color.white);
            Fill(line.rectTransform, size * 0.25f);
            line.rectTransform.offsetMin = new Vector2(size * 0.25f, size * 0.43f);
            line.rectTransform.offsetMax = -line.rectTransform.offsetMin;
            dash = line.gameObject;
            Set(true, false);
        }

        // partly = a dash, some of it is ticked
        public void Set(bool on, bool partly)
        {
            mark.enabled = on && !partly;
            dash.SetActive(on && partly);
        }

        static Image Add(Transform parent, string name, Image like, Color color)
        {
            GameObject go = TraderModdingUtils.NewUIImage(name);
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            if (like != null) image.sprite = like.sprite;
            return image;
        }

        static void Fill(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }
    }

    // First free spot from the top left, like items sorted into a stash
    internal class CellPacker
    {
        readonly int columns;
        readonly List<bool[]> rows = new List<bool[]>();

        public CellPacker(int columns) => this.columns = columns;
        public int Rows => rows.Count;

        public Vector2Int Place(int width, int height)
        {
            for (int y = 0; ; y++)
                for (int x = 0; x <= Math.Max(0, columns - width); x++)
                    if (IsFree(x, y, width, height))
                    {
                        while (rows.Count < y + height) rows.Add(new bool[columns]);
                        for (int row = y; row < y + height; row++)
                            for (int column = x; column < Math.Min(columns, x + width); column++)
                                rows[row][column] = true;
                        return new Vector2Int(x, y);
                    }
        }

        bool IsFree(int x, int y, int width, int height)
        {
            for (int row = y; row < Math.Min(rows.Count, y + height); row++)
                for (int column = x; column < Math.Min(columns, x + width); column++)
                    if (rows[row][column])
                        return false;
            return true;
        }
    }

    // Item picture. The game renders missing ones in the background, so it may show up a moment later.
    internal class ItemIconImage : MonoBehaviour
    {
        ItemIcon icon;
        Image image;

        public static void Attach(GameObject go, Item item)
        {
            ItemIconImage self = go.AddComponent<ItemIconImage>();
            self.image = go.GetComponent<Image>();
            self.image.preserveAspect = true;
            self.image.enabled = false;
            self.icon = ItemViewFactory.LoadItemIcon(item, 1, false);
        }

        void Update()
        {
            if (icon == null || image == null) return;
            Sprite sprite = icon.Sprite;
            if (sprite == null || image.sprite == sprite) return;
            image.sprite = sprite;
            image.enabled = true;
        }
    }

    internal class TextTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public string text;
        public GunPicture gunPicture;
        public string partId;
        public Action clicked;
        public Action<bool> hovered;
        bool shown;

        public void OnPointerEnter(PointerEventData eventData)
        {
            shown = true;
            if (gunPicture != null) gunPicture.Highlight(partId, GetComponent<RectTransform>());
            hovered?.Invoke(true);
            SimpleTooltip? tooltip = text != null && ItemUiContext.Instance != null ? ItemUiContext.Instance.Tooltip : null;
            if (tooltip == null) return;
            // Not Show(text): the modding stats helper hooks that one to add the stats of the hovered slot, and there is none here
            tooltip.SetText(text);
            ((Tooltip)tooltip).Show(new Vector2(10f, 10f), 0.3f);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) clicked?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();
        void OnDisable() => Hide();

        void Hide()
        {
            if (!shown) return;
            shown = false;
            if (gunPicture != null) gunPicture.Highlight(null, null);
            hovered?.Invoke(false);
            if (text != null) ItemUiContext.Instance?.Tooltip?.Close();
        }
    }
}
