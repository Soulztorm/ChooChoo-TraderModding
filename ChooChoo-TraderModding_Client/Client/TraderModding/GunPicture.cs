using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT.AssetsManager;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using Il2CppInterop.Runtime.Attributes;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;
using UnityEngine.UI;

namespace TraderModding
{
    // Stash picture of an item with a glowing outline around some of its parts.
    // Rendered by the game's own icon renderer: once with everything, then once per part with all other parts hidden,
    // which leaves a mask of the part in exactly the same spot.
    internal class GunPicture : MonoBehaviour
    {
        public GunPicture(IntPtr pointer) : base(pointer) { }

        // Icy blue: grey gets lost on the guns, green and the stronger blue already mean something else on the slots
        public static readonly Color32 comesAlongColor = new Color32(150, 210, 255, 255);

        Image gun;
        RawImage outline;
        RawImage highlight;

        PartMasks masks;
        Outliner.Look look;
        HashSet<string> detached, comesAlong;
        Texture2D outlineTexture;
        int outlineVersion;
        string wantedHighlight;
        RectTransform wantedFrom;
        PartLine line;
        readonly Dictionary<string, (Texture2D texture, Vector2 center)> highlights = new Dictionary<string, (Texture2D, Vector2)>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        bool destroyed;

        // The lines go in here, on top of everything else in it
        public Transform lineParent;

        // width = how wide the picture is on screen, in UI units.
        [HideFromIl2Cpp]
        public static GunPicture Attach(GameObject go, Item root, float width, HashSet<string> detached, HashSet<string> comesAlong, Color outlineColor)
        {
            GunPicture self = go.AddComponent<GunPicture>();
            self.gun = go.GetComponent<Image>();
            self.gun.raycastTarget = false;
            self.outline = self.AddLayer("Outline");
            self.highlight = self.AddLayer("Highlight");

            // The plain picture is usually there already
            ItemIconImage.Attach(go, root);
            self.detached = detached;
            self.comesAlong = comesAlong;
            self.Render(root, width, detached.Concat(comesAlong).ToList(), outlineColor);
            return self;
        }

        // Outline other parts. Only the ones it was made with, there are no masks for the rest.
        [HideFromIl2Cpp]
        public void SetParts(HashSet<string> detached, HashSet<string> comesAlong)
        {
            if (this.detached.SetEquals(detached) && this.comesAlong.SetEquals(comesAlong)) return;
            this.detached = detached;
            this.comesAlong = comesAlong;
            // Not rendered yet = it takes the new ones when it is
            if (masks != null && masks.parts.Count > 0)
                DrawOutline();
        }

        [HideFromIl2Cpp]
        async void DrawOutline()
        {
            int version = ++outlineVersion;
            try
            {
                PartMasks source = masks;
                Outliner.Look with = look;
                byte[][] strong = source.parts.Where(part => detached.Contains(part.Key)).Select(part => part.Value).ToArray();
                byte[][] weak = source.parts.Where(part => comesAlong.Contains(part.Key)).Select(part => part.Value).ToArray();
                Outliner.Rgb weakColor = new Outliner.Rgb(comesAlongColor.r, comesAlongColor.g, comesAlongColor.b);
                byte[] pixels = strong.Length + weak.Length == 0 ? null
                    : await Task.Run(() => Outliner.Outline(strong, weak, source.width, source.height, with, weakColor));
                // Clicked again in the meantime
                if (destroyed || version != outlineVersion) return;

                Texture2D old = outlineTexture;
                outlineTexture = pixels != null ? Upload(pixels, source, with) : null;
                outline.texture = outlineTexture;
                outline.enabled = outlineTexture != null;
                if (old != null)
                {
                    owned.Remove(old);
                    Destroy(old);
                }
            }
            catch (Exception e)
            {
                ModLog.Error("[TraderModding] Outlining the parts failed: " + e);
            }
        }

        // Light up one part and draw a line to it from its tile, null = none
        [HideFromIl2Cpp]
        public async void Highlight(string partId, RectTransform from)
        {
            wantedHighlight = partId;
            wantedFrom = from;
            line?.Hide();
            if (highlight == null) return;

            if (partId == null || masks == null || !masks.parts.TryGetValue(partId, out byte[] mask))
            {
                highlight.enabled = false;
                return;
            }

            if (!highlights.TryGetValue(partId, out var ready))
            {
                PartMasks source = masks;
                Outliner.Look with = look;
                var (pixels, x, y) = await Task.Run(() =>
                {
                    var center = Outliner.Center(mask, source.width, source.height);
                    return (Outliner.Highlight(mask, source.width, source.height, with), center.x, center.y);
                });
                if (destroyed) return;
                if (!highlights.TryGetValue(partId, out ready))
                    highlights[partId] = ready = (Upload(pixels, source, with), new Vector2(x, y));
            }
            if (wantedHighlight != partId) return;
            highlight.texture = ready.texture;
            highlight.enabled = true;

            if (wantedFrom != null && lineParent != null)
            {
                line ??= new PartLine(lineParent, new Color32(look.color.r, look.color.g, look.color.b, 255));
                RectTransform own = gun.rectTransform;
                Rect area = own.rect;
                line.Show(wantedFrom, own.TransformPoint(new Vector3(area.x + ready.center.x * area.width, area.y + ready.center.y * area.height, 0f)));
            }
        }

        [HideFromIl2Cpp]
        async void Render(Item root, float width, List<string> parts, Color outlineColor)
        {
            try
            {
                IntVec2 cells = ItemViewFactory.GetCellPixelSize(root.CalculateCellSize());
                // About 2 pixels per UI unit is enough for 1440p and up
                int scale = Mathf.Clamp(Mathf.RoundToInt(width * 2f / cells.X), 1, 6);
                IntVec2 size = new IntVec2(cells.X * scale, cells.Y * scale);

                PartMasks rendered = await PartMasks.Render(root, size, parts, () => destroyed);
                if (rendered == null) return;
                if (destroyed)
                {
                    rendered.DestroySprite();
                    return;
                }

                masks = rendered;
                owned.Add(rendered.sprite.texture);
                owned.Add(rendered.sprite);
                // Now, not at the end of the frame: it could still put the plain picture back, and the game may throw that away
                DestroyImmediate(GetComponent<ItemIconImage>());
                gun.sprite = rendered.sprite;
                gun.enabled = true;
                if (rendered.parts.Count == 0) return;      // just a sharper picture

                Color32 color = outlineColor;
                look = new Outliner.Look(rendered.width / width, new Outliner.Rgb(color.r, color.g, color.b));
                DrawOutline();

                if (wantedHighlight != null)
                    Highlight(wantedHighlight, wantedFrom);
            }
            catch (Exception e)
            {
                // The plain picture stays
                ModLog.Error("[TraderModding] Outlining the parts failed: " + e);
            }
        }

        [HideFromIl2Cpp]
        Texture2D Upload(byte[] rgba, PartMasks source, Outliner.Look with)
        {
            int w = source.width + 2 * with.pad, h = source.height + 2 * with.pad;
            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.LoadRawTextureData(rgba);
            texture.Apply(false, true);
            owned.Add(texture);

            // The glow goes past the edges of the picture
            foreach (RawImage layer in new[] { outline, highlight })
            {
                RectTransform rect = layer.rectTransform;
                rect.anchorMin = new Vector2(-(float)with.pad / source.width, -(float)with.pad / source.height);
                rect.anchorMax = Vector2.one - rect.anchorMin;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            return texture;
        }

        [HideFromIl2Cpp]
        RawImage AddLayer(string layerName)
        {
            GameObject go = TraderModdingUtils.NewUIObject(layerName);
            go.transform.SetParent(transform, false);
            RawImage layer = go.AddComponent<RawImage>();
            layer.raycastTarget = false;
            layer.enabled = false;
            return layer;
        }

        void OnDestroy()
        {
            destroyed = true;
            foreach (UnityEngine.Object thing in owned)
                if (thing != null)
                    Destroy(thing);
            owned.Clear();
            highlights.Clear();
            masks = null;
        }
    }

    // Thin line with a soft glow from a tile to a spot on the gun, and a dot at the end like the slots in the modding screen have
    internal class PartLine
    {
        const float LineHeight = 9f;    // most of it is glow, the line itself is about 1.5
        const float DotSize = 13f;
        static Texture2D lineTexture, dotTexture;

        readonly RectTransform parent;
        readonly RawImage line, dot;

        public PartLine(Transform parent, Color color)
        {
            this.parent = parent.GetComponent<RectTransform>();
            if (lineTexture == null)
            {
                // Bright in the middle, then the same fade as the outlines
                lineTexture = Icons.Make(1, 36, (x, y) => Mathf.Max(Mathf.Clamp01((0.17f - Mathf.Abs(y)) * 18f), 0.35f * (1f - Mathf.Abs(y)) * (1f - Mathf.Abs(y))));
                dotTexture = Icons.Make(52, 52, (x, y) =>
                {
                    float r = Mathf.Sqrt(x * x + y * y);
                    return Mathf.Max(Mathf.Clamp01((0.42f - r) * 26f), 0.5f * Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r));
                });
            }
            line = Add("Line", lineTexture, color);
            dot = Add("Dot", dotTexture, color);
        }

        public void Show(RectTransform tile, Vector3 targetInWorld)
        {
            // Everything in the coordinates of the parent
            Vector2 target = parent.InverseTransformPoint(targetInWorld);
            Rect tileRect = tile.rect;
            Vector2 center = parent.InverseTransformPoint(tile.TransformPoint(tileRect.center));

            // Starts where it leaves the tile
            Vector2 way = target - center;
            float leaves = Mathf.Min(tileRect.width / 2f / Mathf.Max(Mathf.Abs(way.x), 0.001f), tileRect.height / 2f / Mathf.Max(Mathf.Abs(way.y), 0.001f));
            Vector2 start = center + way * Mathf.Min(leaves, 1f);
            way = target - start;

            RectTransform rect = line.rectTransform;
            rect.localPosition = start;
            rect.sizeDelta = new Vector2(way.magnitude, LineHeight);
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            dot.rectTransform.localPosition = target;

            line.transform.SetAsLastSibling();
            dot.transform.SetAsLastSibling();
            line.enabled = dot.enabled = true;
        }

        public void Hide()
        {
            if (line != null) line.enabled = false;
            if (dot != null) dot.enabled = false;
        }

        RawImage Add(string name, Texture2D texture, Color color)
        {
            GameObject go = TraderModdingUtils.NewUIObject(name);
            go.transform.SetParent(parent, false);
            // The parent arranges its children, not this one
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            RawImage image = go.AddComponent<RawImage>();
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.pivot = new Vector2(name == "Line" ? 0f : 0.5f, 0.5f);
            rect.sizeDelta = new Vector2(DotSize, DotSize);
            return image;
        }
    }

    // Small white pictures made from distance functions, tinted by whatever shows them
    internal static class Icons
    {
        static Texture2D arrow, padlock, swap;
        static Sprite detach, cart;

        public static Texture2D Arrow => arrow != null ? arrow : arrow = FromShape((x, y) =>
            Mathf.Min(Segment(x, y, -0.62f, 0f, 0.6f, 0f), Segment(x, Mathf.Abs(y), 0.18f, 0.44f, 0.62f, 0f)) - 0.075f);

        public static Texture2D Lock => padlock != null ? padlock : padlock = FromShape((x, y) =>
        {
            float body = Box(x, y + 0.24f, 0.4f, 0.3f) - 0.06f;
            // Half a ring on two short legs
            float shackle = y > 0.22f ? Mathf.Abs(Mathf.Sqrt(x * x + (y - 0.22f) * (y - 0.22f)) - 0.27f) : Segment(Mathf.Abs(x), y, 0.27f, 0.22f, 0.27f, 0f);
            return Mathf.Min(body, shackle - 0.07f);
        });

        // Two arrows, there and back
        public static Texture2D Swap => swap != null ? swap : swap = FromShape((x, y) =>
        {
            if (y < 0f) { x = -x; y = -y; }
            y -= 0.4f;
            return Mathf.Min(Segment(x, y, -0.7f, 0f, 0.7f, 0f), Segment(x, Mathf.Abs(y), 0.38f, 0.3f, 0.7f, 0f)) - 0.1f;
        }, false);

        // A scope coming off its rail
        public static Sprite Detach => detach != null ? detach : detach = ToSprite(FromShape((x, y) =>
        {
            float bar = Box(x, y + 0.82f, 0.86f, 0.09f);
            float tooth = Box(Mathf.Repeat(x + 0.86f, 0.344f) - 0.172f, y + 0.65f, 0.105f, 0.1f);
            float rail = Mathf.Min(bar, Mathf.Max(tooth, Mathf.Abs(x) - 0.86f));
            float arrow = Segment(Mathf.Abs(x), y, 0f, -0.034f, 0.24f, -0.25f) - 0.075f;

            y -= 0.6f;
            float scope = Box(x, y, 0.7f, 0.095f);
            scope = Mathf.Min(scope, Polygon(x, y, scopeFront));
            scope = Mathf.Min(scope, Polygon(x, y, scopeBack));
            scope = Mathf.Min(scope, Box(x - 0.05f, y - 0.17f, 0.1f, 0.12f));                   // turret
            scope = Mathf.Min(scope, Box(Mathf.Abs(x - 0.05f) - 0.25f, y + 0.2f, 0.07f, 0.13f));   // rings
            return Mathf.Min(Mathf.Min(rail, arrow), scope);
        }, false));

        static readonly float[] scopeFront = { -0.82f, -0.2f, -0.82f, 0.2f, -0.5f, 0.2f, -0.3f, 0.08f, -0.3f, -0.08f, -0.5f, -0.2f };
        static readonly float[] scopeBack = { 0.82f, -0.16f, 0.82f, 0.16f, 0.55f, 0.16f, 0.4f, 0.08f, 0.4f, -0.08f, 0.55f, -0.16f };

        public static Sprite Cart => cart != null ? cart : cart = ToSprite(FromShape((x, y) =>
        {
            float frame = Mathf.Min(Segment(x, y, -0.92f, 0.62f, -0.66f, 0.62f), Segment(x, y, -0.66f, 0.62f, -0.36f, -0.38f));
            frame = Mathf.Min(frame, Segment(x, y, -0.36f, -0.38f, 0.66f, -0.38f)) - 0.07f;
            float wx = Mathf.Abs(x - 0.16f) - 0.36f, wy = y + 0.68f;
            float wheels = Mathf.Sqrt(wx * wx + wy * wy) - 0.14f;
            float whole = Mathf.Min(Mathf.Min(frame, wheels), Polygon(x, y, basket) - 0.03f);
            float slots = float.MaxValue;
            for (int i = -1; i <= 1; i++)
                slots = Mathf.Min(slots, Box(x - 0.18f - i * (0.31f + (y - 0.12f) * 0.1f), y - 0.12f, 0.045f, 0.15f));
            return Mathf.Max(whole, -slots);
        }, false));

        static readonly float[] basket = { -0.52f, 0.4f, 0.9f, 0.4f, 0.7f, -0.16f, -0.36f, -0.16f };

        // shape = signed distance, the picture goes from -1 to 1 on both axes. glow = same soft one as the outlines.
        // Every mip level is drawn for its size, so it's sharp no matter how big it ends up on screen.
        static Texture2D FromShape(Func<float, float, float> shape, bool glow = true)
        {
            const int Size = 128;
            List<byte> pixels = new List<byte>();
            for (int size = Size; size > 0; size /= 2)
            {
                int level = size;
                pixels.AddRange(Draw(level, level, (x, y) =>
                {
                    float distance = shape(x, y);
                    float edge = Mathf.Clamp01(0.5f - distance * level / 2f);
                    if (!glow) return edge;
                    float fade = 1f - Mathf.Clamp01(distance / 0.3f);
                    return Mathf.Max(edge, 0.4f * fade * fade);
                }));
            }
            return Upload(pixels.ToArray(), Size, Size, true);
        }

        static Sprite ToSprite(Texture2D texture)
        {
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // Corners as x, y, x, y...
        static float Polygon(float x, float y, float[] corners)
        {
            float distance = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = corners.Length - 2; i < corners.Length; j = i, i += 2)
            {
                float ax = corners[i], ay = corners[i + 1], bx = corners[j], by = corners[j + 1];
                distance = Mathf.Min(distance, Segment(x, y, ax, ay, bx, by));
                if (ay > y != by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax)
                    inside = !inside;
            }
            return inside ? -distance : distance;
        }

        static float Segment(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            float px = x - ax - dx * t, py = y - ay - dy * t;
            return Mathf.Sqrt(px * px + py * py);
        }

        static float Box(float x, float y, float halfWidth, float halfHeight)
        {
            float dx = Mathf.Abs(x) - halfWidth, dy = Mathf.Abs(y) - halfHeight;
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        // alpha(x, y), both from -1 to 1, y goes up
        public static Texture2D Make(int width, int height, Func<float, float, float> alpha) => Upload(Draw(width, height, alpha), width, height, false);

        static byte[] Draw(int width, int height, Func<float, float, float> alpha)
        {
            byte[] pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
                    pixels[i + 3] = (byte)(255f * alpha((x + 0.5f) / width * 2f - 1f, (y + 0.5f) / height * 2f - 1f));
                }
            return pixels;
        }

        static Texture2D Upload(byte[] pixels, int width, int height, bool mipmaps)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, mipmaps);
            texture.wrapMode = TextureWrapMode.Clamp;
            if (mipmaps) texture.filterMode = FilterMode.Trilinear;
            texture.hideFlags = HideFlags.HideAndDontSave;      // kept for the next time
            texture.LoadRawTextureData(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }

    // The rendered item and the coverage (0-255 per pixel) of the parts asked for
    internal class PartMasks
    {
        public Sprite sprite;
        public int width, height;
        public readonly Dictionary<string, byte[]> parts = new Dictionary<string, byte[]>();

        public void DestroySprite()
        {
            if (sprite == null) return;
            UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }

        public static async Task<PartMasks> Render(Item root, IntVec2 size, IEnumerable<string> partIds, Func<bool> cancelled)
        {
            ItemIconCreator creator = Singleton<ItemIconCreator>.Instance;
            await creator.PrepareCameraAsync().AsManaged();

            // The game renders a copy, so parts are matched by the slots they sit in
            Dictionary<string, string> idByPath = new Dictionary<string, string>();
            HashSet<string> wanted = new HashSet<string>(partIds);
            foreach (Item part in root.GetAllItems())
                if (wanted.Contains(part.Id))
                    idByPath[SlotPath(part, root.Id)] = part.Id;

            PartMasks result = new PartMasks { width = size.X, height = size.Y };
            Exception error = null;
            bool finished = false;

            async void Capture(GameObject model, PreviewPivot pivot, Il2CppSystem.Threading.Tasks.TaskCompletionSource<Sprite> done)
            {
                List<Renderer> renderers = new List<Renderer>();
                try
                {
                    // The game frames it while it's still switched off. The bounds of one from the pool can be outdated then: empty picture.
                    model.SetActive(true);
                    result.sprite = creator.CaptureSpriteOfModel(model, ref size, pivot);

                    Dictionary<string, List<Renderer>> renderersByPart = SplitByPart(model, idByPath, renderers);
                    int inThisFrame = 0;
                    foreach (var part in renderersByPart)
                    {
                        // A few per frame, so it doesn't hitch
                        if (++inThisFrame > 3)
                        {
                            inThisFrame = 1;
                            await Task.Yield();
                        }
                        if (cancelled() || model == null) break;

                        foreach (Renderer renderer in renderers)
                            renderer.forceRenderingOff = true;
                        foreach (Renderer renderer in part.Value)
                            renderer.forceRenderingOff = false;
                        result.parts[part.Key] = CaptureMask(creator, model, size, pivot);
                    }
                }
                catch (Exception e)
                {
                    error = e;
                }
                finally
                {
                    // Models go back into a pool
                    foreach (Renderer renderer in renderers)
                        if (renderer != null)
                            renderer.forceRenderingOff = false;
                    finished = true;
                    done.TrySetResult(result.sprite);
                }
            }

            var rendering = creator.RenderModel(root, new Func<GameObject, PreviewPivot, Il2CppSystem.Threading.Tasks.Task<Sprite>>((model, pivot) =>
            {
                var done = new Il2CppSystem.Threading.Tasks.TaskCompletionSource<Sprite>();
                Capture(model, pivot, done);
                return done.Task;
            })).Cast<Il2CppSystem.Threading.Tasks.Task>();

            while (!finished && !rendering.IsCompleted)
                await Task.Yield();

            if (error != null)
            {
                result.DestroySprite();
                throw error;
            }
            if (result.sprite == null)
                throw new Exception("The game could not render " + root.ShortName + ": " + rendering.Exception?.ToString());
            return result;
        }

        static byte[] CaptureMask(ItemIconCreator creator, GameObject model, IntVec2 size, PreviewPivot pivot)
        {
            // Switched off after every capture, and an inactive model has no bounds to frame it by
            model.SetActive(true);

            IconShadow shadow = creator._renderCamera?._iconShadow;
            bool hadShadow = shadow != null && shadow.enabled;
            if (hadShadow) shadow.enabled = false;
            Sprite sprite = null;
            try
            {
                sprite = creator.CaptureSpriteOfModel(model, ref size, pivot);
                Span<Color32> pixels = sprite.texture.GetPixels32().AsSpan();
                byte[] mask = new byte[pixels.Length];
                for (int i = 0; i < mask.Length; i++)
                    mask[i] = pixels[i].a;
                return mask;
            }
            finally
            {
                if (hadShadow) shadow.enabled = true;
                if (sprite != null)
                {
                    UnityEngine.Object.Destroy(sprite.texture);
                    UnityEngine.Object.Destroy(sprite);
                }
            }
        }

        // Every renderer belongs to the closest part above it
        static Dictionary<string, List<Renderer>> SplitByPart(GameObject model, Dictionary<string, string> idByPath, List<Renderer> all)
        {
            Dictionary<IntPtr, string> idByView = new Dictionary<IntPtr, string>();
            ContainerCollectionView view = model.GetComponent<AssetPoolObject>()?.ContainerCollectionView;
            if (view != null)
                foreach (ContainerCollectionView.SlotView slot in view.ContainerBones.Values)
                    if (slot?.Item != null && slot.ItemView != null)
                        idByView[slot.ItemView.Pointer] = idByPath.TryGetValue(SlotPath(slot.Item, null), out string id) ? id : null;

            var byPart = new Dictionary<string, List<Renderer>>();
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff) continue;
                all.Add(renderer);

                string owner = null;
                for (Transform t = renderer.transform; t != null && t.Pointer != model.transform.Pointer; t = t.parent)
                    if (idByView.TryGetValue(t.Pointer, out owner))
                        break;
                if (owner == null) continue;
                if (!byPart.TryGetValue(owner, out var list))
                    byPart[owner] = list = new List<Renderer>();
                list.Add(renderer);
            }
            return byPart;
        }

        // "mod_reciever/mod_barrel/mod_muzzle"
        static string SlotPath(Item part, string rootId)
        {
            string path = "";
            for (Item item = part; item != null && item.Id != rootId; )
            {
                Slot slot = item.CurrentAddress?.Container?.TryCast<Slot>();
                if (slot == null || slot.ParentItem == null) break;
                path = slot.ID + "/" + path;
                item = slot.ParentItem;
            }
            return path;
        }
    }

    // Turns masks into overlay pictures (RGBA, bottom row first, pad pixels bigger on every side). Runs in the background, so nothing
    // from Unity in here, not even Mathf: those calls go into the game's runtime, which doesn't know this thread.
    internal static class Outliner
    {
        internal readonly struct Rgb
        {
            public readonly byte r, g, b;
            public Rgb(byte r, byte g, byte b) { this.r = r; this.g = g; this.b = b; }
        }

        internal readonly struct Look
        {
            public readonly int pad;            // glow radius in pixels
            public readonly float line;         // solid part of it
            public readonly Rgb color;

            public Look(float pixelsPerUnit, Rgb color)
            {
                pad = (int)MathF.Ceiling(9f * pixelsPerUnit);
                line = 1.4f * pixelsPerUnit;
                this.color = color;
            }
        }

        // Glow around strong (everything in it as one shape), a thinner line with less glow around weak
        public static byte[] Outline(byte[][] strong, byte[][] weak, int width, int height, Look look, Rgb weakColor)
        {
            int w = width + 2 * look.pad, h = height + 2 * look.pad;
            float[] strongMask = Union(strong, width, height, look.pad);
            float[] weakMask = Union(weak, width, height, look.pad);
            float[] strongDistance = DistanceOutside(strongMask, w, h);
            float[] weakDistance = weak.Length > 0 ? DistanceOutside(weakMask, w, h) : null;

            byte[] pixels = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                float front = strong.Length > 0 ? Glow(strongDistance[i], look) * (1f - strongMask[i]) : 0f;
                float back = weakDistance != null
                    ? MathF.Max(0.9f * Clamp01(look.line * 0.8f + 0.5f - weakDistance[i]), 0.6f * Glow(weakDistance[i], look, false)) * (1f - weakMask[i]) * (1f - strongMask[i])
                    : 0f;
                Put(pixels, i, look.color, front, weakColor, back);
            }
            return pixels;
        }

        // One part, filled
        public static byte[] Highlight(byte[] mask, int width, int height, Look look)
        {
            int w = width + 2 * look.pad, h = height + 2 * look.pad;
            float[] coverage = Union(new[] { mask }, width, height, look.pad);
            float[] distance = DistanceOutside(coverage, w, h);
            Rgb white = new Rgb(255, 255, 255);

            byte[] pixels = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                float line = Clamp01(look.line + 0.5f - distance[i]) * (1f - coverage[i]);
                Put(pixels, i, white, line, look.color, MathF.Max(0.45f * coverage[i], Glow(distance[i], look) * (1f - coverage[i])));
            }
            return pixels;
        }

        // Middle of a part (0 to 1), or the spot of it closest to there if the middle isn't on it
        public static (float x, float y) Center(byte[] mask, int width, int height)
        {
            double sumX = 0, sumY = 0;
            long count = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (mask[y * width + x] > 127) { sumX += x; sumY += y; count++; }
            if (count == 0) return (0.5f, 0.5f);

            double middleX = sumX / count, middleY = sumY / count, closest = double.MaxValue;
            int bestX = 0, bestY = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (mask[y * width + x] <= 127) continue;
                    double distance = (x - middleX) * (x - middleX) + (y - middleY) * (y - middleY);
                    if (distance < closest) { closest = distance; bestX = x; bestY = y; }
                }
            return ((bestX + 0.5f) / width, (bestY + 0.5f) / height);
        }

        // Solid right at the part, then fading out
        static float Glow(float distance, Look look, bool withLine = true)
        {
            if (distance >= look.pad) return 0f;
            float solid = withLine ? Clamp01(look.line + 0.5f - distance) : 0f;
            float fade = 1f - Clamp01((distance - look.line) / (look.pad - look.line));
            return MathF.Max(solid, 0.6f * fade * fade);
        }

        static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        static void Put(byte[] pixels, int i, Rgb front, float frontAlpha, Rgb back, float backAlpha)
        {
            float alpha = frontAlpha + backAlpha * (1f - frontAlpha);
            float share = alpha > 0f ? frontAlpha / alpha : 1f;
            pixels[i * 4] = (byte)(back.r + (front.r - back.r) * share);
            pixels[i * 4 + 1] = (byte)(back.g + (front.g - back.g) * share);
            pixels[i * 4 + 2] = (byte)(back.b + (front.b - back.b) * share);
            pixels[i * 4 + 3] = (byte)(alpha * 255f + 0.5f);
        }

        static float[] Union(byte[][] masks, int width, int height, int pad)
        {
            int w = width + 2 * pad;
            float[] union = new float[w * (height + 2 * pad)];
            foreach (byte[] mask in masks)
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        // Adds up, so there's no seam where two parts share a pixel
                        ref float covered = ref union[(y + pad) * w + x + pad];
                        covered += (1f - covered) * (mask[y * width + x] / 255f);
                    }
            return union;
        }

        // Distance in pixels to the edge of the shape, 0 inside (exact euclidean transform, Felzenszwalb & Huttenlocher)
        static float[] DistanceOutside(float[] mask, int w, int h)
        {
            const float Far = 1e10f;
            float[] squared = new float[w * h];
            for (int i = 0; i < squared.Length; i++)
            {
                // Half covered = the edge goes through the middle of the pixel
                float toEdge = MathF.Max(0f, 0.5f - mask[i]);
                squared[i] = mask[i] <= 0f ? Far : toEdge * toEdge;
            }

            int longest = Math.Max(w, h);
            float[] line = new float[longest], borders = new float[longest + 1];
            int[] parabolas = new int[longest];
            for (int x = 0; x < w; x++) Transform(squared, x, w, h);
            for (int y = 0; y < h; y++) Transform(squared, y * w, 1, w);
            for (int i = 0; i < squared.Length; i++) squared[i] = MathF.Sqrt(squared[i]);
            return squared;

            void Transform(float[] values, int start, int step, int count)
            {
                for (int i = 0; i < count; i++) line[i] = values[start + i * step];
                int last = 0;
                parabolas[0] = 0;
                borders[0] = float.NegativeInfinity;
                borders[1] = float.PositiveInfinity;
                for (int q = 1; q < count; q++)
                {
                    float crossing;
                    while (true)
                    {
                        int p = parabolas[last];
                        crossing = (line[q] - line[p] + (float)q * q - (float)p * p) / (2f * (q - p));
                        if (crossing > borders[last] || last == 0) break;
                        last--;
                    }
                    if (crossing <= borders[last]) { parabolas[last] = q; }
                    else { last++; parabolas[last] = q; borders[last] = crossing; }
                    borders[last + 1] = float.PositiveInfinity;
                }
                for (int i = 0, k = 0; i < count; i++)
                {
                    while (borders[k + 1] < i) k++;
                    float offset = i - parabolas[k];
                    values[start + i * step] = offset * offset + line[parabolas[k]];
                }
            }
        }
    }
}
