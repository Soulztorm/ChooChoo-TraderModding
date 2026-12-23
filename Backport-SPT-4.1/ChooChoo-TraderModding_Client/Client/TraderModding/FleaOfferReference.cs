using System;
using EFT;
using EFT.InventoryLogic;

namespace TraderModding
{
    // Minimal stand-in for a ragfair Offer. The purchase operation only sends the offer id,
    // the count and the money references, so that's all we need to fill in.
    internal class FleaOfferReference : IExchangeable
    {
        public FleaOfferReference(string offerId)
        {
            Id = offerId;
        }

        public string Id { get; }
        public IExchangeRequirement[] Requirements => Array.Empty<IExchangeRequirement>();
        public Item Item => null;
        public EMemberCategory MemberType => EMemberCategory.Default;
        public int CurrentItemCount => 1;
        public bool OnlyMoney => true;
        public bool SellInOnePiece => false;
        public DateTime EndTime => DateTime.MaxValue;
        public int BuyRestrictionMax => 0;
        public int BuyRestrictionCurrent { get; set; }
    }
}
