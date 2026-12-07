using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Privacy policy, terms of use and the 13+ age check, shown inside the game.
// Owner-confirmed facts (2026-12-07): run by Virtual Universo, contact
// shaikh.mohammad1099@gmail.com, players worldwide, minimum age 13.
// Draft text: have a lawyer review it before the game takes payments.
public static class Legal
{
    public const string Company = "Virtual Universo";
    public const string Contact = "shaikh.mohammad1099@gmail.com";
    public const int MinAge = 13;
    const string Age = "13"; // MinAge as text, so the policy strings stay constant
    public const string Updated = "7 December 2026";

    const string Privacy =
"<b>PRIVACY POLICY</b>\nSwing State: Rage Edition  -  last updated " + Updated + "\n\n" +
"<b>Who we are</b>\nThe game is run by " + Company + ", which decides how your data is used. Contact: " + Contact + "\n\n" +
"<b>What we collect</b>\n" +
"- Account: your username and password. The password goes straight to Unity's sign-in service; we never see it.\n" +
"- Game data: player name, level, scores, coins, colour, paint, settings and achievements.\n" +
"- Friends: your friends list, friend requests and whether you are online.\n" +
"- Multiplayer: lobby name and code, your player ID and the network address needed to connect you to another player.\n" +
"- On your device: a sign-in token and a copy of your game data, kept so you stay signed in and can play offline.\n" +
"We do not collect your real name, email, location, contacts or payment details. There are no ads, no analytics and no tracking cookies.\n\n" +
"<b>Why we use it</b>\nOnly to run the game: your account, saving progress across devices, friends, and online co-op. Legal basis (UK/EU GDPR): performing our agreement with you to provide the game. We never sell your data or use it for advertising.\n\n" +
"<b>Who handles it for us</b>\nUnity Technologies runs our servers: sign-in, cloud saves, friends, lobbies and relay connections. Data may be stored outside your country, including the USA, under Unity's safeguards. The game page is hosted by the site you play it on.\n\n" +
"<b>How long we keep it</b>\nUntil you ask us to delete your account. We delete it within 30 days of your request. Lobby data lasts only while the lobby is open.\n\n" +
"<b>Your rights</b>\nYou can ask to see, correct, export or delete your data, or object to how we use it. Email " + Contact + " from any address and include your username. We reply within 30 days.\n" +
"- UK/EU: you may also complain to your data protection authority (in the UK, the ICO).\n" +
"- India: our grievance contact is " + Contact + ". You may also complain to the Data Protection Board of India.\n" +
"- USA: you have the rights your state law gives you. We do not sell or share personal data.\n\n" +
"<b>Children</b>\nYou must be " + Age + " or older to make an account. Players under 18 in India, or under the age of digital consent where they live, need a parent or guardian's permission. If we learn a child under " + Age + " has an account, we delete it. Parents can contact " + Contact + ".\n\n" +
"<b>Other players</b>\nOther players see your username, colour, paint and online status. Do not put personal details in your username.\n\n" +
"<b>Changes</b>\nWe will update the date above and tell you in the game if anything important changes.";

    const string Terms =
"<b>TERMS OF USE</b>\nSwing State: Rage Edition  -  last updated " + Updated + "\n\n" +
"<b>Agreement</b>\nBy making an account or playing, you agree to these terms and our Privacy Policy. The game is provided by " + Company + ". Contact: " + Contact + "\n\n" +
"<b>Age</b>\nYou must be " + Age + " or older. If you are under 18, or under the age of digital consent where you live, a parent or guardian must agree to these terms for you. The game shows cartoon blood.\n\n" +
"<b>Your account</b>\nKeep your password secret. You are responsible for what happens on your account. Usernames must not be offensive, impersonate someone or contain personal details.\n\n" +
"<b>Playing with others</b>\nBe respectful. No cheating, hacking, modifying the game, exploiting bugs, harassing other players or disrupting the servers. We may suspend or delete accounts that break these rules.\n\n" +
"<b>Coins and items</b>\nCoins, paint and other items are earned in the game, have no money value, cannot be exchanged for money and may be changed or reset as the game develops. The game is currently free. If paid items are added later, prices and refund terms will be shown before you buy.\n\n" +
"<b>The game</b>\nThe game is in development and provided as it is. It may change, have bugs, lose progress or be unavailable. As far as the law allows, we are not liable for indirect losses or for lost game progress. Nothing here limits rights you have under your local consumer law.\n\n" +
"<b>Ownership</b>\nThe game, its art, code and name belong to " + Company + " and its licensors. You may play it for personal, non-commercial use.\n\n" +
"<b>Ending</b>\nYou can stop playing and ask us to delete your account at any time.\n\n" +
"<b>Changes and contact</b>\nWe may update these terms and will change the date above. Questions: " + Contact;

    static readonly Color Panel = new Color(0.04f, 0.06f, 0.09f, 1f);
    static readonly Color Link = new Color(0.25f, 0.27f, 0.33f);

    public static void ShowPrivacy(Transform canvas) { Show(canvas, Privacy); }
    public static void ShowTerms(Transform canvas) { Show(canvas, Terms); }

    // Full-screen readable page with scrolling and a CLOSE button.
    static void Show(Transform canvas, string body)
    {
        var root = new GameObject("LegalPage", typeof(RectTransform));
        root.transform.SetParent(canvas, false);
        var rt = (RectTransform)root.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        root.AddComponent<Image>().color = Panel; // also blocks clicks to the screen behind

        var view = new GameObject("View", typeof(RectTransform), typeof(RectMask2D));
        view.transform.SetParent(root.transform, false);
        var vrt = (RectTransform)view.transform;
        vrt.anchorMin = new Vector2(0.5f, 0f); vrt.anchorMax = new Vector2(0.5f, 1f);
        vrt.sizeDelta = new Vector2(1000f, -190f);
        vrt.anchoredPosition = new Vector2(0f, 35f);
        view.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f); // something to drag on

        var text = LobbyUI.MakeText(view.transform, "Text", 24f, Vector2.zero, new Vector2(960f, 100f), Color.white);
        text.text = body;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.textWrappingMode = TextWrappingModes.Normal;
        var trt = text.rectTransform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = Vector2.zero;
        text.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = view.AddComponent<ScrollRect>();
        scroll.content = trt;
        scroll.viewport = vrt;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        var close = LobbyUI.MakeButton(root.transform, "Close", "CLOSE", Vector2.zero, new Vector2(300f, 64f),
            new Color(0.85f, 0.62f, 0.1f), 26f, () => Object.Destroy(root), out _);
        var crt = (RectTransform)close.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0f);
        crt.anchoredPosition = new Vector2(0f, 40f);
    }

    // Two small links side by side, e.g. under the login card or in settings.
    public static void AddLinks(Transform parent, Transform canvas, Vector2 at)
    {
        LobbyUI.MakeButton(parent, "PrivacyLink", "PRIVACY POLICY", at + new Vector2(-130f, 0f), new Vector2(240f, 44f),
            Link, 18f, () => ShowPrivacy(canvas), out _);
        LobbyUI.MakeButton(parent, "TermsLink", "TERMS OF USE", at + new Vector2(130f, 0f), new Vector2(240f, 44f),
            Link, 18f, () => ShowTerms(canvas), out _);
    }
}
