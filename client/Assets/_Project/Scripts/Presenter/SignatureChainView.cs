#nullable enable
using System;
using System.Collections.Generic;
using Chiki.Client.Driver;
using Chiki.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Chiki.Client.Presenter
{
    /// <summary>
    /// The Signature Chain beside the card plate (PRD 3.3.6.1, 3.3.6.2): a panel of three boxes,
    /// one per banked card, filling from the bottom in the order the cards were sent. A filled
    /// box wears its card's Category colour (PRD 3.4.2) — Attack red, Defense blue, Ability
    /// green — and the chain empties when the Signature triggers. Read from the battle after
    /// every event; nothing here decides what is banked.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SignatureChainView : MonoBehaviour, IBattlePresenter
    {
        public const string UiKind = "ui";
        public const string PanelId = "signature-chain";

        /// <summary>A filled box's id is this prefix and its Category's id (<c>signature-chain-attack</c>).</summary>
        public const string BoxIdPrefix = "signature-chain-";

        /// <summary>The chain art is drawn at 0.375 of its pixel size like the rest of the battle art.</summary>
        public const float ArtScale = 0.375f;

        /// <summary>The panel art, 250 by 680, and a box's fill, 204 square.</summary>
        public static readonly Vector2 PanelSize = new Vector2(250f * ArtScale, 680f * ArtScale);
        public const float BoxSize = 204f * ArtScale;

        /// <summary>The three boxes' centres from the panel's centre, first banked at the bottom: the art's boxes sit 215 px apart.</summary>
        public static readonly float[] BoxY = { -215f * ArtScale, 0f, 215f * ArtScale };

        private readonly List<Image> _boxes = new List<Image>();
        private readonly List<string> _shown = new List<string>();
        private Func<Slot, CardDefinition?>? _cardInSlot;

        public RectTransform Rect { get; private set; } = null!;

        public Image Panel { get; private set; } = null!;

        /// <summary>The three boxes, first banked first; a box is active only while it holds a card.</summary>
        public IReadOnlyList<Image> Boxes => _boxes;

        /// <summary>The card ids the boxes show, in the order they were banked.</summary>
        public IReadOnlyList<string> Shown => _shown;

        public static SignatureChainView Build(BattleDriver driver, RectTransform parent, Vector2 position, Func<Slot, CardDefinition?>? cardInSlot)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var root = HudFactory.Rect("SignatureChain", parent, position, PanelSize);
            var view = root.gameObject.AddComponent<SignatureChainView>();
            view.Rect = root;
            view._cardInSlot = cardInSlot;

            var panel = new LinePiece(UiKind, PanelId, new Color(0.1f, 0.1f, 0.12f, 0.9f));
            view.Panel = HudFactory.StretchedImage("Panel", root, panel.Tint, panel.Sprite);

            for (int i = 0; i < Tuning.SignatureChainSlots && i < BoxY.Length; i++)
            {
                var box = HudFactory.Image("Box" + (i + 1), root, Color.white, new Vector2(0f, BoxY[i]), new Vector2(BoxSize, BoxSize));
                box.gameObject.SetActive(false);
                view._boxes.Add(box);
            }

            if (driver.Battle != null)
            {
                view.Refresh(driver.Battle);
            }

            driver.AttachPresenter(view);
            return view;
        }

        public void OnBattleEvent(Sim.Battle battle, BattleEvent battleEvent)
        {
            Refresh(battle);
        }

        /// <summary>Fills one box per banked card in its Category's colour and empties the rest.</summary>
        public void Refresh(Sim.Battle battle)
        {
            var chain = battle.SignatureChain;
            _shown.Clear();
            for (int i = 0; i < _boxes.Count; i++)
            {
                var box = _boxes[i];
                bool filled = i < chain.Count;
                if (filled)
                {
                    _shown.Add(chain[i]);
                    var category = CategoryOf(chain[i]);
                    if (category.HasValue)
                    {
                        var piece = new LinePiece(UiKind, BoxIdPrefix + SlotWidget.CategoryId(category.Value), SlotWidget.ColorOf(category.Value));
                        HudFactory.SetSprite(box, piece.Sprite);
                        box.color = piece.Tint;
                    }
                    else
                    {
                        HudFactory.SetSprite(box, null);
                        box.color = Color.gray;
                    }
                }

                if (box.gameObject.activeSelf != filled)
                {
                    box.gameObject.SetActive(filled);
                }
            }
        }

        /// <summary>The Category of a banked card, found among the cards the slots hold; null when no slot holds it.</summary>
        private CardCategory? CategoryOf(string cardId)
        {
            if (_cardInSlot == null)
            {
                return null;
            }

            foreach (var slot in Slot.All)
            {
                var card = _cardInSlot(slot);
                if (card != null && card.Id == cardId)
                {
                    return card.Category;
                }
            }

            return null;
        }
    }
}
