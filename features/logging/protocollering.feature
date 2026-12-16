#language: nl

# @logging is nodig: de hooks in dan-stepdefs-logging.js leggen de beginstand van de console vast.
@logging
Functionaliteit: Protocollering in de requestlog
  Als beheerder
  wil ik in de requestlog zien van welke personen gegevens zijn geleverd
  zodat ik vragen over protocollering kan beantwoorden

  De gegevens staan in 'metadata.protocollering' van zowel de 'insecure' als de 'secure' logregel van een request.

  Achtergrond:
    Gegeven de persoon met burgerservicenummer '000000024' heeft de volgende gegevens
    | pl_id |
    | 1001  |

  Regel: 'metadata.protocollering' bevat de pl_id's van de personen waarvan gegevens zijn geleverd

    Scenario: Er is een persoon geleverd
      Gegeven de response van de downstream api heeft de volgende headers
      | x-geleverde-pls |
      | 1001            |
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan hebben de 'insecure' en 'secure' logregel de volgende waarden
      | veld                      | waarde |
      | metadata.protocollering.0 | 1001   |

    Scenario: Er is geen persoon geleverd
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000025                       |
      | fields              | naam                            |
      Dan bevatten de 'insecure' en 'secure' logregel niet de volgende velden
      | veld                    |
      | metadata.protocollering |
