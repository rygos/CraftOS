"""An internal assignment links to a message without disclosing its contents."""
from json import dumps
from uuid import uuid4


def verify_internal_tasks(call, post, permit, require, sql, root, company, customer, actor, peer):
    def uid():
        return str(uuid4())

    path = root + '/communication/customers/' + customer
    messages = path + '/messages'
    tasks = path + '/tasks'
    content = {'companyId': company, 'subject': 'Rückruf am Freitag', 'body': 'Vertraulicher Gesprächsinhalt',
               'private': False}

    def message(**changes):
        item = post(messages, content | {'requestId': uid()} | changes)
        return messages + '/' + item['message']['id']

    original = message()
    team = message(companyId=None)
    private = message(private=True)
    require({o['userId'] for o in call('a', original + '/assignees')} == {actor, peer}
            and {o['userId'] for o in call('a', team + '/assignees')} == {actor, peer}
            and [o['userId'] for o in call('a', private + '/assignees')] == [actor],
            'The active team is selectable, but a private message may only become a personal task')
    data = {'requestId': uid(), 'title': 'Termin bestätigen', 'responsibleId': peer, 'due': '2027-03-08'}
    post(private + '/tasks', data, 404)
    post(original + '/tasks', data | {'responsibleId': uid()}, 404)
    post(original + '/tasks', data | {'due': None}, 400)
    post(original + '/tasks', data | {'messageId': uid()}, 400)
    post(original + '/tasks', data | {'title': ' '}, 400)
    post(original.replace(customer, uid()) + '/tasks', data, 404)
    post(original.replace(root, '/' + uid()) + '/tasks', data, 404)
    created = post(original + '/tasks', data)
    post(original + '/tasks', data | {'title': 'Anderer Betreff'}, 409)
    require(created == post(original + '/tasks', data) and created['responsible']['userId'] == peer
            and created['due'] == data['due'] and created['messageId'] == original.split('/')[-1]
            and created['title'] == data['title'] and not created['canFinish'],
            'A message creates one independently named assignment with due date and responsible person')
    early = post(team + '/tasks', data | {'requestId': uid(), 'due': '2027-02-19', 'title': 'Termin vormerken'})
    own = post(private + '/tasks', data | {'requestId': uid(), 'responsibleId': actor, 'title': 'Eigene Aufgabe'})
    call('b', tasks, expected=403)
    rights = ('crm.customers.read', 'communication.tasks.read')
    permit(*rights)
    rows = call('b', tasks)['items']
    require([r['id'] for r in rows] == [early['id'], created['id']] and all(not row['canFinish'] for row in rows)
            and all(row['messageId'] is None for row in rows) and own['id'] not in dumps(rows) and
            all(text not in dumps(rows) for text in (content['subject'], content['body'], created['messageId'])),
            'Task-only access returns due dates in order without references, private tasks, message subjects or bodies')
    require(call('b', tasks + '?after=' + early['id'])['items'] == [rows[1]], 'Task paging resumes after the due date and identifier')
    call('b', tasks + '?after=' + own['id'], expected=409)
    done = tasks + '/' + created['id'] + '/completion'
    call('b', original, expected=403)
    post(done, {}, 403, 'b')
    post(done, {}, 403)
    permit(*rights, 'communication.messages.read')
    rows = call('b', tasks)['items']
    require(rows[0]['messageId'] is None and rows[1]['messageId'] == created['messageId']
            and call('b', original)['body'] == content['body'], 'The original message can only be opened in its own scope')
    call('b', team, expected=404)
    call('b', private, expected=404)
    call('b', original + '/assignees', expected=403)
    permit(*rights, 'communication.tasks.edit')
    post(original + '/tasks', data | {'requestId': uid()}, 403, 'b')
    post(tasks + '/' + own['id'] + '/completion', {}, 404, 'b')
    outcome = post(done, {}, account='b')
    require(outcome['completedAt'] and outcome['messageId'] is None and not outcome['canFinish']
            and post(done, {}, account='b') == outcome and call('b', tasks + '?completed=true')['items'] == [outcome]
            and len(call('b', tasks)['items']) == 1 and call('a', tasks + '?completed=true')['items'][0]['messageId']
            and sql('SELECT communication.task_grants_ok(),(SELECT count(*) FROM communication.internal_task),'
                    '(SELECT count(*) FROM communication.task_completion)', role='craftos_host_runtime').stdout.strip() == 't|0|0',
            'After message rights are withdrawn only the assignee can complete the assignment, once, without the original')
    revision = call('a', root)['revision']
    call('a', root + '/organization/companies/' + company + '/members/' + peer, method='DELETE',
         body={'revision': revision})
    require(not call('b', tasks + '?completed=true')['items'] and len(call('b', tasks)['items']) == 1,
            'Revoking company access also withdraws that company’s assignments')
