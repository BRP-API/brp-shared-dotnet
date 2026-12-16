#language: nl

# @logging is nodig: de hooks in dan-stepdefs-logging.js leggen de beginstand van de console vast.
@logging
Functionaliteit: Autorisatie in de requestlog
  Als beheerder
  wil ik in de requestlog zien op basis waarvan een afnemer wel of niet geautoriseerd is
  zodat ik vragen over autorisatie kan beantwoorden

  De gegevens staan in 'metadata.autorisatie' van zowel de 'insecure' als de 'secure' logregel van een request.

  Regel: 'metadata.autorisatie.Claims' bevat de claims van de geauthenticeerde consumer

    Scenario: Afnemer met een gemeentecode
      Gegeven de geauthenticeerde consumer heeft de volgende 'claim' gegevens
      | naam         | waarde |
      | afnemerID    | 000008 |
      | gemeenteCode | 0800   |
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan hebben de 'insecure' en 'secure' logregel de volgende waarden
      | veld                                     | waarde                |
      | metadata.autorisatie.Claims.OIN          | 000000099000000080000 |
      | metadata.autorisatie.Claims.afnemerID    | 000008                |
      | metadata.autorisatie.Claims.gemeenteCode | 0800                  |

  Regel: Is de afnemer een gemeente, dan staat dat in 'metadata.autorisatie.Gemeente'
    Een gemeente is geautoriseerd voor de gegevens van haar eigen inwoners; er wordt dan geen autorisatieregel gebruikt.

    Scenario: Afnemer is een gemeente
      Gegeven de geauthenticeerde consumer heeft de volgende 'claim' gegevens
      | naam         | waarde |
      | afnemerID    | 000008 |
      | gemeenteCode | 0800   |
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan hebben de 'insecure' en 'secure' logregel de volgende waarden
      | veld                          | waarde                       |
      | metadata.autorisatie.Gemeente | afnemer: 8 is gemeente '800' |
      En bevatten de 'insecure' en 'secure' logregel niet de volgende velden
      | veld                       |
      | metadata.autorisatie.Regel |

  Regel: Is de afnemer geen gemeente, dan staat de gebruikte autorisatieregel in 'metadata.autorisatie.Regel'

    Scenario: Afnemer is geen gemeente
      Gegeven de afnemer met indicatie '000008' heeft de volgende 'autorisatie' gegevens
      | Rubrieknummer ad hoc (35.95.60) | Medium ad hoc (35.95.67) | Datum ingang (35.99.98) |
      | 10120 10210                     | N                        | 20201128                |
      En de geauthenticeerde consumer heeft de volgende 'claim' gegevens
      | naam      | waarde |
      | afnemerID | 000008 |
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | burgerservicenummer             |
      Dan hebben de 'insecure' en 'secure' logregel de volgende waarden
      | veld                                            | waarde      |
      | metadata.autorisatie.Regel.AfnemerCode          | 8           |
      | metadata.autorisatie.Regel.RubrieknummerAdHoc   | 10120 10210 |
      | metadata.autorisatie.Regel.AdHocMedium          | N           |
      | metadata.autorisatie.Regel.TabelRegelStartDatum | 20201128    |
      En bevatten de 'insecure' en 'secure' logregel niet de volgende velden
      | veld                          |
      | metadata.autorisatie.Gemeente |

  Regel: Is de afnemer niet geautoriseerd, dan staat de reden in 'metadata.autorisatie.NietGeautoriseerd'

    Scenario: Afnemer is niet geautoriseerd voor een gevraagd veld
      Gegeven de afnemer met indicatie '000008' heeft de volgende 'autorisatie' gegevens
      | Rubrieknummer ad hoc (35.95.60) | Medium ad hoc (35.95.67) | Datum ingang (35.99.98) |
      | 10120                           | N                        | 20201128                |
      En de geauthenticeerde consumer heeft de volgende 'claim' gegevens
      | naam      | waarde |
      | afnemerID | 000008 |
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | geslacht                        |
      Dan hebben de 'insecure' en 'secure' logregel de volgende waarden
      | veld                                   | waarde                                                 |
      | metadata.autorisatie.NietGeautoriseerd | afnemer '8' is niet geautoriseerd voor fields geslacht |
