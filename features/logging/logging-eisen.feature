#language: nl

# @logging is nodig: de hooks in dan-stepdefs-logging.js en gegeven-stepdefs-logging.js
# leggen de beginstand van de console vast en starten een gestopte downstream api weer op.
@logging
Functionaliteit: Logging naar de console
  Als beheerder
  wil ik dat een API alleen naar de console logt, met per log-event een gemaskeerde en een ongemaskeerde logregel
  zodat de logs via stdout kunnen worden verzameld en de toegang tot ongemaskeerde gegevens apart kan worden geregeld

  Regel: Er wordt alleen naar de console gelogd, niet naar een bestand

    Scenario: Raadpleging
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan heeft de container geen logbestanden en geen log-volumes

  Regel: Elke regel op de console is een ECS-logregel
    Dit geldt ook voor de regels die bij het opstarten worden geschreven.
    Er is dus geen uitvoer in platte tekst (bootstrap-logger, debug-template).

    Scenario: Opstarten en raadpleging
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan is elke regel op de console van de container een ECS-logregel

  Regel: Een request levert precies één 'insecure' en één 'secure' logregel op

    Scenario: Geslaagde raadpleging (2xx)
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan zijn er precies één 'insecure' en één 'secure' logregel geschreven

    Scenario: Raadpleging met een ongeldig burgerservicenummer (4xx)
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 12345678                        |
      | fields              | naam                            |
      Dan zijn er precies één 'insecure' en één 'secure' logregel geschreven

    Scenario: De downstream api is niet beschikbaar (5xx)
      Gegeven de downstream api is niet beschikbaar
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan zijn er precies één 'insecure' en één 'secure' logregel geschreven

  Regel: De 'insecure' logregel bevat de request- en response-body als gestructureerde data waarin de PII-velden zijn gemaskeerd, en niet als tekst

    Scenario: Burgerservicenummer in de request
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan bevat de 'insecure' logregel de volgende velden
      | veld                  |
      | metadata.request.body |
      En bevat de 'insecure' logregel niet de volgende velden
      | veld                      |
      | http.request.body.content |
      En bevat de 'insecure' logregel niet de waarde '000000024'

    Scenario: Response met een foutmelding
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 12345678                        |
      | fields              | naam                            |
      Dan bevat de 'insecure' logregel de volgende velden
      | veld                   |
      | metadata.request.body  |
      | metadata.response.body |
      En bevat de 'insecure' logregel niet de volgende velden
      | veld                       |
      | http.request.body.content  |
      | http.response.body.content |

  Regel: De 'secure' logregel bevat ongemaskeerde PII en de ruwe request- en response-body

    Scenario: Burgerservicenummer in de request
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan bevat de 'secure' logregel de volgende velden
      | veld                      |
      | http.request.body.content |
      En bevat de 'secure' logregel de waarde '000000024'

    Scenario: Response met een foutmelding
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 12345678                        |
      | fields              | naam                            |
      Dan bevat de 'secure' logregel de volgende velden
      | veld                       |
      | http.request.body.content  |
      | http.response.body.content |

  Regel: De response-body wordt alleen gelogd bij een response met een foutmelding (statuscode 4xx of 5xx)
    Bij een geslaagde response (statuscode 2xx) wordt de response-body niet gelogd.
    De 'insecure' logregel bevat de response-body als 'metadata.response.body', de 'secure' logregel als 'http.response.body.content'.

    Scenario: Geslaagde raadpleging (2xx)
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan bevat de 'insecure' logregel niet de volgende velden
      | veld                   |
      | metadata.response.body |
      En bevat de 'secure' logregel niet de volgende velden
      | veld                       |
      | http.response.body.content |

    Scenario: Raadpleging met een ongeldig burgerservicenummer (4xx)
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 12345678                        |
      | fields              | naam                            |
      Dan bevat de 'insecure' logregel de volgende velden
      | veld                   |
      | metadata.response.body |
      En bevat de 'secure' logregel de volgende velden
      | veld                       |
      | http.response.body.content |

    Scenario: De downstream api is niet beschikbaar (5xx)
      Gegeven de downstream api is niet beschikbaar
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan bevat de 'insecure' logregel de volgende velden
      | veld                   |
      | metadata.response.body |
      En bevat de 'secure' logregel de volgende velden
      | veld                       |
      | http.response.body.content |

  Regel: De 'insecure' logregel bevat geen access token
    De 'secure' logregel mag het access token wel bevatten: in productie is een access token zeer beperkt geldig.

    Scenario: Raadpleging met een Bearer access token
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan bevat de 'insecure' logregel geen access token

  Regel: Meldingen die tijdens een request ontstaan, staan in 'metadata.meldingen' van de requestlog en niet in een eigen logregel
    Een melding over een niet-beschikbare downstream api of database noemt de downstream api of database zoals die in de configuratie van de API staat.

    Scenario: De downstream api is niet beschikbaar
      Gegeven de downstream api is niet beschikbaar
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan zijn er precies één 'insecure' en één 'secure' logregel geschreven
      En heeft de 'insecure' en 'secure' logregel een melding in metadata.meldingen met een tekst waarin 'referentie-api:5010' voorkomt

    Scenario: De database is niet beschikbaar bij het lezen van de autorisatie
      Gegeven de geauthenticeerde consumer heeft de volgende 'claim' gegevens
      | naam      | waarde |
      | afnemerID | 000008 |
      En de database is niet beschikbaar
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan zijn er precies één 'insecure' en één 'secure' logregel geschreven
      En heeft de 'insecure' en 'secure' logregel een melding in metadata.meldingen met een tekst waarin 'rvig_haalcentraal_testdata' voorkomt

    Scenario: De database is niet beschikbaar bij het protocolleren
      Gegeven de geauthenticeerde consumer heeft de volgende 'claim' gegevens
      | naam         | waarde |
      | afnemerID    | 000008 |
      | gemeenteCode | 0800   |
      En de response van de downstream api heeft de volgende headers
      | x-geleverde-pls |
      | 1001            |
      En de database is niet beschikbaar
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                          |
      | type                | RaadpleegMetBurgerservicenummer |
      | burgerservicenummer | 000000024                       |
      | fields              | naam                            |
      Dan zijn er precies één 'insecure' en één 'secure' logregel geschreven
      En heeft de 'insecure' en 'secure' logregel een melding in metadata.meldingen met een tekst waarin 'rvig_haalcentraal_testdata' voorkomt
