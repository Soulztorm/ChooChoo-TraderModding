using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;

namespace TraderModding
{
    // Where a part of the build comes from
    internal enum EPartSource
    {
        None,       // you don't have (enough of) it
        InUse,      // attached to something else
        Loose,      // loose in the stash, or on something loose that goes onto the gun as well
        OnGun
    }

    // Hands out the parts you own to the slots of the build, one each. Two identical sights need two of them,
    // the game only checks if there is any. Same order as the game's assembler, so it's what really ends up on the gun.
    internal class BuildParts
    {
        class Need
        {
            public Item item;
            public MongoID tpl;
            public string path;
            public EPartSource source;
        }

        readonly List<Need> needs = new List<Need>();
        readonly Dictionary<MongoID, EPartSource> byItem = new Dictionary<MongoID, EPartSource>();
        // Loose parts that go onto the gun, and everything attached to them
        readonly HashSet<MongoID> taken = new HashSet<MongoID>();
        // What's left after that
        readonly HashSet<MongoID> spareOnGun = new HashSet<MongoID>();
        readonly HashSet<MongoID> spareLoose = new HashSet<MongoID>();
        readonly HashSet<MongoID> spareInUse = new HashSet<MongoID>();

        // without: leave this part of the build (and what's on it) out, for what could go there instead
        public BuildParts(Item build, Item body, IEnumerable<Item> loose, IEnumerable<Item> inUse, Item without = null)
        {
            Collect(build, "", without, needs);

            // On the gun already, the ones in the right spot first
            List<Need> installed = new List<Need>();
            Collect(body, "", null, installed);
            installed.RemoveAll(part => Give(needs.Find(need => need.source == EPartSource.None && need.tpl == part.tpl && need.path == part.path), EPartSource.OnGun));
            foreach (Need part in installed)
                if (!Give(FindNeed(part.tpl), EPartSource.OnGun))
                    spareOnGun.Add(part.tpl);

            var looseByTpl = new Dictionary<MongoID, Queue<Item>>();
            foreach (Item part in loose)
            {
                MongoID tpl = part.TemplateId;
                if (!looseByTpl.TryGetValue(tpl, out var same))
                    looseByTpl[tpl] = same = new Queue<Item>();
                same.Enqueue(part);
            }
            foreach (Need need in needs)
                if (need.source == EPartSource.None && looseByTpl.TryGetValue(need.tpl, out var same) && same.Count > 0)
                    Take(same.Dequeue(), need);
            foreach (var same in looseByTpl)
                if (same.Value.Count > 0)
                    spareLoose.Add(same.Key);

            foreach (Item part in inUse)
                if (!taken.Contains(part.Id) && !Give(FindNeed(part.TemplateId), EPartSource.InUse))
                    spareInUse.Add(part.TemplateId);

            foreach (Need need in needs)
                byItem[need.item.Id] = need.source;
        }

        // A part of the build
        public bool TryGetSource(Item item, out EPartSource source) => byItem.TryGetValue(item.Id, out source);

        // One more of these
        public EPartSource SpareSource(MongoID tpl) =>
            spareOnGun.Contains(tpl) ? EPartSource.OnGun :
            spareLoose.Contains(tpl) ? EPartSource.Loose :
            spareInUse.Contains(tpl) ? EPartSource.InUse : EPartSource.None;

        public bool IsTaken(Item item) => taken.Contains(item.Id);

        // Parts of the build the assembler has nothing for
        public IEnumerable<Item> Missing()
        {
            foreach (Need need in needs)
                if (need.source == EPartSource.None || need.source == EPartSource.InUse)
                    yield return need.item;
        }

        Need FindNeed(MongoID tpl) => needs.Find(need => need.source == EPartSource.None && need.tpl == tpl);

        static bool Give(Need need, EPartSource source)
        {
            if (need == null) return false;
            need.source = source;
            return true;
        }

        // The assembler takes a loose part with everything on it that the build needs too
        void Take(Item part, Need need)
        {
            need.source = EPartSource.Loose;
            taken.Add(part.Id);
            foreach (Slot slot in ((CompoundItem)part).Slots)
            {
                if (!(slot.ContainedItem is Mod attached)) continue;
                Need attachedNeed = FindNeed(attached.TemplateId);
                if (attachedNeed != null)
                    Take(attached, attachedNeed);
                else
                    // Not needed, but it would come along
                    spareLoose.Add(attached.TemplateId);
            }
        }

        // Parents before what's on them, last slot first, like the assembler
        static void Collect(Item item, string path, Item without, List<Need> parts)
        {
            if (!(item is CompoundItem parent)) return;
            var slots = parent.Slots;
            for (int i = slots.Length - 1; i >= 0; i--)
            {
                if (!(slots[i].ContainedItem is Mod part) || without != null && part.Id == without.Id) continue;
                string partPath = path + "/" + slots[i].ID;
                parts.Add(new Need { item = part, tpl = part.TemplateId, path = partPath });
                Collect(part, partPath, without, parts);
            }
        }
    }
}
