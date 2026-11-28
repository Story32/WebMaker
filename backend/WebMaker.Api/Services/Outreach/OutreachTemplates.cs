using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Pricing;

namespace WebMaker.Api.Services.Outreach;

public record OutreachTemplate(string Key, string Title, string Channel, string Text, string? Note = null);

/// <summary>
/// Telefonmanuskript og beskeder. Husk markedsføringslovens § 10: uopfordrede e-mails/sms'er med markedsføring
/// kræver forudgående samtykke – også til virksomheder. Ring først, og send kun linket når ejeren har sagt ja.
/// </summary>
public static class OutreachTemplates
{
    public static List<OutreachTemplate> For(Business b, string? siteUrl, decimal setup, decimal monthly, SellerOptions seller)
    {
        var cat = CategoryCatalog.Get(b.Category);
        var name = CategoryCatalog.DisplayName(b.Name);
        var who = string.IsNullOrWhiteSpace(b.ContactPerson) ? "" : " " + b.ContactPerson.Split(' ')[0];
        var link = siteUrl ?? "[link]";
        var problem = b.WebsiteStatus switch
        {
            WebsiteStatus.SocialOnly => "I har en Facebook-side, men når folk googler jer, finder de ikke en rigtig hjemmeside",
            WebsiteStatus.BrokenWebsite => "jeres hjemmeside virker ikke rigtigt lige nu",
            _ => "når folk googler jer, finder de ikke en hjemmeside"
        };

        var list = new List<OutreachTemplate>
        {
            new("call", "Telefonmanuskript", "phone", $"""
Hej{who}, det er {seller.Name}{(string.IsNullOrWhiteSpace(seller.Company) ? "" : " fra " + seller.Company)}. Har du et øjeblik?

Jeg ringer fordi jeg laver hjemmesider til lokale virksomheder i området, og jeg lagde mærke til, at {problem}.

Jeg har faktisk allerede lavet et udkast til {name} – med jeres ydelser, telefonnummer, adresse og åbningstider. Må jeg sende dig linket, så du kan se det mens vi snakker?

[Ja → send sms med link]

Den er klar til at gå i luften med det samme. Prisen er {PriceEstimator.Kr(setup)} én gang og {PriceEstimator.Kr(monthly)} om måneden, og så står jeg for drift, opdateringer og ændringer. Ingen binding ud over løbende måned.

Hvad synes du om den? Er der noget, du gerne vil have ændret?
""", "Spørg om lov før du sender linket – så er beskeden ikke uopfordret."),

            new("sms", "SMS med link (efter samtale)", "sms", $"""
Hej{who}! Tak for snakken. Her er udkastet til jeres nye hjemmeside: {link}
Pris: {PriceEstimator.Kr(setup)} + {PriceEstimator.Kr(monthly)}/md. inkl. drift og ændringer. Skriv eller ring, hvis du vil have noget rettet.
Mvh {seller.Name}{(string.IsNullOrWhiteSpace(seller.Phone) ? "" : ", " + seller.Phone)}
""", "Send kun efter ejeren har sagt ja til at modtage linket."),

            new("email", "E-mail med tilbud (efter samtale)", "email", $"""
Emne: Udkast til ny hjemmeside for {name}

Hej{who}

Tak for en god snak. Som lovet er her linket til udkastet til jeres nye hjemmeside:
{link}

Det får I:
• Professionel, mobilvenlig hjemmeside med jeres ydelser, kontaktoplysninger og åbningstider
• Kontaktformular, så kunder kan skrive direkte til jer
• Hosting, sikkerhed og løbende ændringer – I skal ikke tænke på noget
• Eget domæne (fx {CategoryCatalog.Slugify(name)}.dk) kan kobles på

Pris: {PriceEstimator.Kr(setup)} ekskl. moms i opstart og {PriceEstimator.Kr(monthly)} ekskl. moms pr. måned. Ingen binding ud over løbende måned.

Sig til, hvis I vil have tekster, billeder eller farver ændret – så retter jeg det med det samme.

Venlig hilsen
{seller.Name}
{seller.Company}
{seller.Phone}
{seller.Email}
""", "Kun til virksomheder, der har givet samtykke (afkryds 'Samtykke til e-mail')."),

            new("followup", "Opfølgning (sms)", "sms", $"""
Hej{who}, {seller.Name} her. Har du haft tid til at kigge på udkastet til {name}? {link}
Jeg retter gerne noget til, hvis det skal passe endnu bedre. 🙂
""", "Kun hvis I allerede har talt sammen.")
        };
        return list;
    }
}
