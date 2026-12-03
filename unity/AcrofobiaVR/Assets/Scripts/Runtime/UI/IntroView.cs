using Acrofobia.Controls;
using Acrofobia.Core;
using Acrofobia.Data;
using Acrofobia.Suds;
using Acrofobia.UI.Spatial;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Acrofobia.UI
{
    /// <summary>
    /// Disclaimer and step-by-step tutorial shown on startup in the meadow. It is not modal, so the
    /// patient can practice looking around while reading: the window floats below the line of sight and
    /// tags along. Enter or the button advances; the SUDS step opens a practice question.
    /// </summary>
    public sealed class IntroView : UiView
    {
        [SerializeField] private SessionManager session;
        [SerializeField] private SudsManager suds;
        [SerializeField] private SudsPanel sudsPanel;
        [SerializeField] private ModalFocus focus;
        [SerializeField] private MonoBehaviour inputSource;

        private static readonly Step[] Steps =
        {
            new("Prototipo académico",
                "<b>No es una herramienta clínica validada.</b>\nEste prototipo se desarrolló con fines académicos en la ESPE.",
                "Continuar"),
            new("1 · Mirar", "Mueve el mouse para mirar a tu alrededor. Tómate tu tiempo.", "Continuar"),
            new("2 · Moverte", "Pulsa W para avanzar y S para retroceder. Te moverás despacio y solo dentro de la zona de cada nivel.",
                "Continuar"),
            new("3 · Escala SUDS",
                "Cada cierto tiempo te preguntaremos qué tan ansioso te sientes, de 0 (totalmente tranquilo) a 100 (el peor miedo de tu vida). Usa la rueda del mouse o las flechas y confirma con Enter.",
                "Probar la escala", practicesSuds: true),
            new("4 · Botón de calma",
                "Si en algún momento quieres parar, pulsa <b><color=#F2A93B>C</color></b>. Volverás de inmediato a este prado.",
                "Continuar"),
            new("Todo listo",
                "Tu terapeuta iniciará la exposición cuando estés preparado. Mientras tanto, puedes quedarte aquí.",
                "Cerrar"),
        };

        private IPlayerInputSource input;
        private CanvasGroup group;
        private TextMeshProUGUI title;
        private TextMeshProUGUI body;
        private TextMeshProUGUI actionLabel;
        private TextMeshProUGUI progress;
        private int step = -1;

        private bool Active => step >= 0 && step < Steps.Length;

        protected override Vector2 Size => new(1180f, 440f);
        protected override WindowPlacement Placement => WindowPlacement.Front(-6f);
        protected override int SortingOrder => 5;

        protected override void Awake()
        {
            input = (IPlayerInputSource)inputSource;
            base.Awake();
        }

        protected override void Build(RectTransform root)
        {
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;

            var card = Factory.Panel("Card", root, Theme.background);
            UiFactory.Stretch(card.rectTransform);
            UiFactory.Vertical(card.gameObject, 40, 14f);

            progress = Factory.Label(card.transform, "", Theme.smallSize, Theme.accent, true);
            title = Factory.Label(card.transform, "", Theme.titleSize, Theme.textPrimary, true);
            body = Factory.Label(card.transform, "", Theme.bodySize, Theme.textPrimary);
            UiFactory.Size(body, flexibleWidth: 1f).flexibleHeight = 1f;

            var footer = UiFactory.Rect("Footer", card.transform);
            UiFactory.Horizontal(footer.gameObject, 24f, TextAnchor.MiddleRight);
            UiFactory.Size(footer, preferredHeight: 68f);
            var enterHint = Factory.Label(footer, "o pulsa Enter", Theme.smallSize, Theme.textSecondary, alignment: TextAlignmentOptions.Right);
            UiFactory.Size(enterHint, flexibleWidth: 1f);
            Button action = Factory.Button(footer, "Continuar", Advance, ButtonStyle.Primary, 68f);
            UiFactory.Size(action, preferredWidth: 340f, preferredHeight: 68f);
            actionLabel = action.GetComponentInChildren<TextMeshProUGUI>();
        }

        private void OnEnable()
        {
            session.NeutralEntered += OnNeutralEntered;
            session.LevelEntered += OnLevelEntered;
            sudsPanel.Submitted += OnPracticeAnswered;
            input.ConfirmPressed += Advance;
        }

        private void OnDisable()
        {
            session.NeutralEntered -= OnNeutralEntered;
            session.LevelEntered -= OnLevelEntered;
            sudsPanel.Submitted -= OnPracticeAnswered;
            input.ConfirmPressed -= Advance;
        }

        private void Update()
        {
            group.alpha = Mathf.MoveTowards(group.alpha, Active && !focus.AnyOpen ? 1f : 0f, Time.unscaledDeltaTime * 2.5f);
            group.blocksRaycasts = group.alpha > 0.9f;
        }

        private void OnNeutralEntered(NeutralReason reason)
        {
            if (reason == NeutralReason.Startup) Show(0);
        }

        private void OnLevelEntered(LevelDefinition _) => step = -1;

        private void Advance()
        {
            if (!Active || focus.AnyOpen || group.alpha < 0.9f) return;

            if (Steps[step].PracticesSuds)
            {
                suds.Request(SudsTrigger.Practice);
                return;
            }
            Show(step + 1);
        }

        private void OnPracticeAnswered(int value, SudsTrigger trigger)
        {
            if (trigger == SudsTrigger.Practice && Active) Show(step + 1);
        }

        private void Show(int index)
        {
            step = index;
            if (!Active) return;
            if (group.alpha < 0.05f) Recenter();

            var current = Steps[step];
            progress.text = step == 0 ? "Aviso" : $"Tutorial · paso {step} de {Steps.Length - 1}";
            title.text = current.Title;
            body.text = current.Body;
            actionLabel.text = current.Action;
        }

        private readonly struct Step
        {
            public readonly string Title;
            public readonly string Body;
            public readonly string Action;
            public readonly bool PracticesSuds;

            public Step(string title, string body, string action, bool practicesSuds = false)
            {
                Title = title;
                Body = body;
                Action = action;
                PracticesSuds = practicesSuds;
            }
        }
    }
}
