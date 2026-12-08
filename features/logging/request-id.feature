# language: nl
@logging
Functionaliteit: Request-ID header wordt gelogd als trace.id
  Als beheerder van de BRP API
  wil ik dat de waarde van de Request-ID header van een bevraging wordt gelogd als trace.id
  zodat ik de logregels van een bevraging kan terugvinden

  Per bevraging worden 2 logregels gelogd: één waarin de PII gegevens zijn gemaskeerd en één waarin dat niet zo is.

  Regel: De meegestuurde Request-ID waarde wordt gelogd als trace.id

    Scenario: Raadpleeg een persoon met een Request-ID header
      Als personen wordt gezocht met de volgende parameters
      | naam                | waarde                               |
      | type                | RaadpleegMetBurgerservicenummer      |
      | burgerservicenummer | 000000024                            |
      | fields              | naam                                 |
      | header: Request-ID  | 3f1b6c2e-8a4d-4e7f-9b2a-request-id-1 |
      Dan zijn er 2 logregels met trace.id '3f1b6c2e-8a4d-4e7f-9b2a-request-id-1' gelogd
