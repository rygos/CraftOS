"""Two real, synthetic portal sessions shared across the suite's independent tenant cases."""
from secrets import token_urlsafe
from uuid import uuid4

from tenancy_smoke import client


def portal_accounts(base, accounts):
    call = client(base, accounts)

    def account():
        user = call('a', collection='users', method='POST', expected=201,
                    body={'handle': 'vertragskunde.' + uuid4().hex[:12], 'displayName': 'Hafenbau'})
        code = call('a', '/' + user['id'] + '/activation', collection='users', method='POST')['code']
        login = call(None, '/activate', collection='auth', method='POST',
                     body={'code': code, 'password': token_urlsafe(27), 'device': 'Portal'})
        return user['id'], login['access']

    return account(), account()
