"""Synthetic PostgreSQL-backed public CRM configuration/number allocation acceptance."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from uuid import UUID, uuid4

from tenancy_smoke import client


def verify_crm_number_series(base, accounts, sql, require, hold_writes):
    call = client(base, accounts)
    uid = lambda: str(uuid4())
    root = '/' + call('a', method='POST', expected=201, body={'requestId': uid(), 'name': 'Nummernkreis Prüfmandant'})['id']
    other = '/' + call('b', method='POST', expected=201, body={'requestId': uid(), 'name': 'Nummernkreis Fremdmandant'})['id']
    crm, series, transfer = root + '/crm/customers', root + '/crm/number-series/', root + '/transfers'

    def data(number, name='Synthetischer Kunde', contacts=None):
        return {'number': number, 'kind': 'private', 'name': name, 'contacts': contacts}

    def make(account, number, name='Synthetischer Kunde', request=None, expected=201, path=crm, contacts=None):
        return call(account, path, method='POST', body={'requestId': request or uid(), 'customer': data(number, name, contacts)}, expected=expected)

    def config(revision, mode, pattern, digits, first=None):
        return {'revision': revision, 'mode': mode, 'pattern': pattern, 'digits': digits,
                'first': first, 'reason': 'Synthetische Prüfung'}

    def set_series(kind, body, account='a', expected=200, prefix=series):
        return call(account, prefix + kind, method='PUT', body=body, expected=expected)

    def preview(kind, body, expected=200):
        return call('a', series + kind + '/preview', method='POST', body=body, expected=expected)

    require(call('a', series+'customer')['mode']=='manual' and call('a', series+'property')['revision']==0,
            'Both CRM business types start in separate compatible manual mode')
    legacy = make('a','KD-0020')['customer']; legacy_id=legacy['id']
    changed=call('a',crm+'/'+legacy_id,method='PUT',body={'revision':legacy['revision'],'customer':data('KD-0003')})
    require(changed['customer']['number']=='KD-0003','Explicit manual amendment creates a new number without historical renumbering')
    call('a',crm+'/'+legacy_id,method='PUT',body={'revision':changed['customer']['revision'],'customer':data('KD-0020')},expected=409)
    make('a','KD-0020',expected=409)
    archived=make('a','KD-0030')['customer']
    call('a',crm+'/'+archived['id']+'/archive',method='PUT',body={'revision':archived['revision'],'archived':True})
    foreign=make('b','KD-0020',path=other+'/crm/customers')['customer']
    require(foreign['number']=='KD-0020','Identical number in distinct tenant remains legal')
    call('a',other+'/crm/number-series/customer',expected=404)

    props=crm+'/'+legacy_id+'/properties'
    old_property=call('a',props,method='POST',body={'number':'OB-0005','name':'Altobjekt'})['property']
    require(old_property['number']=='OB-0005','Legacy manual property API remains compatible without request ID')

    peer=call('b')['userId']; call('a',root+'/members/'+peer+'?revision=1',method='PUT')
    org=root+'/organization/companies'
    company1=call('a',org,method='POST',body={'name':'Nummern Nord','legalForm':'GmbH','seat':'Bremen','revision':2})['selected']['id']
    company2=call('a',org,method='POST',body={'name':'Nummern Süd','legalForm':'GmbH','seat':'Kiel','revision':3})['selected']['id']
    call('a',org+'/'+company2+'/members/'+peer+'/fields',method='PUT',body={'legalForm':'hidden','seat':'edit','revision':4})
    require(call('b',org+'/'+company2)['selected']['id']==company2,'Second account has company access only to the other society')
    call('b',org+'/'+company1,expected=404)
    matrix=root+'/permissions'; member=call('a',matrix)['members'][0]; membership=member['membershipId']
    def assign(revision,*rights):
        call('a',matrix+'/members/'+peer,method='PUT',body={'membershipId':membership,'revision':revision,'roleIds':[],'allow':list(rights),'deny':[]})
    assign(0,'crm.customers.read')
    require(not call('b',series+'customer')['canChange'],'Customer reader cannot configure series')
    call('b',series+'property',expected=403)
    set_series('customer',config(0,'automatic','KD-{NR}',4,31),'b',403)
    make('b','KD-0031',expected=403)
    assign(1,'crm.customers.read','crm.customers.edit','crm.properties.read','crm.properties.edit')
    sql_context=f"BEGIN; SELECT set_config('craftos.tenant_id','{root[1:]}',true),set_config('craftos.actor_id','{peer}',true),set_config('craftos.membership_id','{membership}',true),set_config('craftos.crm_customers','edit',true);"
    require(sql(sql_context+f"UPDATE crm.customer SET number='KD-0020',revision=revision+1 WHERE id='{legacy_id}'; COMMIT;",role='craftos_host_runtime',allow_error=True).returncode!=0,
            'Direct runtime SQL cannot revert a manual customer to its own historical alias')
    require(call('a',crm+'/'+legacy_id)['customer']['number']=='KD-0003','Rejected reverse alias preserves current customer')
    owner=call('a')['userId']; owner_membership=sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{root[1:]}' AND user_id='{owner}'").stdout.strip()
    owner_sql=f"BEGIN; SELECT set_config('craftos.tenant_id','{root[1:]}',true),set_config('craftos.actor_id','{owner}',true),set_config('craftos.membership_id','{owner_membership}',true),set_config('craftos.crm_customers','edit',true),set_config('craftos.crm_contacts','edit',true),set_config('craftos.consolidate','owner',true);"
    forged_import=sql(owner_sql+f"UPDATE crm.customer SET number='KD-0098',revision=1 WHERE id='{legacy_id}'; INSERT INTO crm.import_link(tenant_id,origin,kind,reference,customer_id,actor_id,imported_at) VALUES ('{root[1:]}','tooltime','customer','SYNTH-REASSIGN','{legacy_id}','{owner}',now()); INSERT INTO crm.customer_number_claim(tenant_id,number,customer_id,origin,actor_id,occurred_at,kind) VALUES ('{root[1:]}','KD-0098','{legacy_id}','import','{owner}',now(),'customer'); COMMIT;",role='craftos_host_runtime',allow_error=True)
    require(forged_import.returncode!=0 and 'import customer claim not bound to a new original import' in forged_import.stderr,
            'Direct owner-import scope cannot recast an existing customer as a new imported number, even with reset revision and matching fake import link')
    require(call('a',crm+'/'+legacy_id)['customer']['number']=='KD-0003','Rejected false import leaves current and historical numbers untouched')
    set_series('customer',config(0,'automatic','KD-{NR}',4,31),'b',403)
    plan=preview('customer',config(0,'automatic','KD-{NR}',4,1))
    require(plan['minimum']==31 and plan['next']==31 and plan['example']=='KD-0031' and call('a',series+'customer')['revision']==0,
            'Preview includes archived and historical exact claims without reserving or configuring numbers')
    set_series('customer',config(0,'automatic','KD-{NR}',4,30),expected=409)
    enabled=set_series('customer',config(0,'automatic','KD-{NR}',4,31))
    require(enabled['revision']==1 and enabled['example']=='KD-0031','Owner explicitly enables actual CRM allocator')
    # The owned test connection holds the exact number-type lock until the
    # actual five-second application lock timeout returns a CRM conflict.
    # No generic callback/other module SQLSTATE is translated by this check.
    before = call('a', series+'customer')
    key = UUID(root[1:]).hex + '/customer'
    request = uid()
    with hold_writes(key, crm_number_series=True):
        call('a', crm, method='POST', expected=409, timeout=10,
             body={'requestId': request, 'customer': data(None)})
    require(call('a', series+'customer') == before and not sql(
        f"SELECT id FROM crm.customer WHERE tenant_id='{root[1:]}' AND request_id='{request}'").stdout.strip(),
        'Actual CRM number lock timeout returns conflict without reserving or creating a customer')
    forged_auto=sql(owner_sql+f"UPDATE crm.customer SET number='KD-0031',revision=1 WHERE id='{legacy_id}'; UPDATE crm.number_series_floor SET next=32 WHERE tenant_id='{root[1:]}' AND kind='customer'; INSERT INTO crm.customer_number_claim(tenant_id,number,customer_id,origin,actor_id,occurred_at,kind,sequence,edition) VALUES ('{root[1:]}','KD-0031','{legacy_id}','automatic','{owner}',now(),'customer',31,1); COMMIT;",role='craftos_host_runtime',allow_error=True)
    require(forged_auto.returncode!=0 and 'automatic customer claim not bound to exact edition and floor' in forged_auto.stderr,
            'Direct SQL cannot recast an existing manual customer as a new automatic root even with matching counter and reset revision')
    require(call('a',series+'customer')['next']==31 and call('a',crm+'/'+legacy_id)['customer']['number']=='KD-0003','Rejected false automatic assignment rolls back floor and customer')
    set_series('customer',config(0,'automatic','KD-{NR}',4,100),expected=409)
    make('a','KD-0031',expected=400)
    make('a',None,expected=400,contacts=[{'name':'Invalid','email':'not-an-email'}])
    # The exact timed-out request can allocate once the owned lock is released.
    req=request; first=make('a',None,request=req)
    require(first['customer']['number']=='KD-0031' and first['numberImmutable'] and make('a',None,request=req)==first,
            'Automatic create is exact, immutable, and lost-response replay consumes one number')
    make('a',None,'Changed',request=req,expected=409)
    require(call('a',series+'customer')['next']==32,'Malformed/override/replay mismatch did not advance floor')
    with ThreadPoolExecutor(4) as pool:
        done=list(pool.map(lambda i: make('a' if i%2==0 else 'b',None,'Parallel '+str(i))['customer'],range(20)))
    require(sorted(x['number'] for x in done)==[f'KD-{v:04}' for v in range(32,52)] and len({x['id'] for x in done})==20,
            'Two independent accounts allocate twenty consecutive tenant-wide numbers without duplication')
    pplan=preview('property',config(0,'automatic','OB-{NR}',4,1))
    require(pplan['minimum']==6 and pplan['next']==6,'Property floor remains independent of customer sequence')
    set_series('property',config(0,'automatic','OB-{NR}',4,6))
    call('a',props,method='POST',body={'number':None,'name':'Missing request'},expected=400)
    prop_req=uid(); prop_body={'number':None,'name':'Neues Objekt','requestId':prop_req}
    with ThreadPoolExecutor(2) as pool:
        copies=list(pool.map(lambda _: call('a',props,method='POST',body=prop_body),range(2)))
    require(copies[0]==copies[1] and copies[0]['property']['number']=='OB-0006' and call('a',series+'property')['next']==7,
            'Property ID/digest receipts make concurrent lost-response retry exactly once')
    call('a',props,method='POST',body=prop_body|{'name':'Andere Eingabe'},expected=409)
    call('a',crm+'/'+first['customer']['id']+'/properties',method='POST',body=prop_body,expected=409)
    require(call('a',series+'property')['next']==7 and call('a',series+'customer')['next']==52,'Property conflicts leave both counters stable')

    # Explicit import: format and archived/alias checks remain exact, preview protects proposed floor in ticket.
    legacy_csv=('Kundennummer;Firma;Vorname;Nachname;E-Mail;Telefon\r\nKD-0100;;Lena;Import;import@example.test;123\r\n').encode()
    trans={'profile':'tooltime','format':'csv','content':b64encode(legacy_csv).decode()}
    import1=call('a',transfer+'/preview',method='POST',body=trans)
    require(import1['numberContinuation']['currentNext']==52 and import1['numberContinuation']['proposedNext']==101 and call('a',series+'customer')['next']==52,
            'Import preview exposes exact safe continuation but changes nothing')
    make('a',None)  # advance after preview; same file and row counts no longer suffice for acceptance
    call('a',transfer+'/commit',method='POST',body={'file':trans,'ticket':import1['ticket'],'confirmed':True},expected=409)
    import2=call('a',transfer+'/preview',method='POST',body=trans)
    require(import2['numberContinuation']['currentNext']==53 and import2['numberContinuation']['proposedNext']==101,'New preview rebinds actual floor')
    confirmed=call('a',transfer+'/commit',method='POST',body={'file':trans,'ticket':import2['ticket'],'confirmed':True})
    require(confirmed['committed'] and call('a',series+'customer')['next']==101 and make('a',None)['customer']['number']=='KD-0101',
            'Confirmed original import keeps its assigned number and advances automatic allocation beyond exact high-water')
    call('a',transfer+'/commit',method='POST',body={'file':trans,'ticket':import2['ticket'],'confirmed':True},expected=409)

    set_series('customer',config(1,'manual','KD-{NR}',4))
    call('a',crm+'/'+first['customer']['id'],method='PUT',body={'revision':1,'customer':data('KD-0900')},expected=409)
    require(make('a','KD-0200')['customer']['number']=='KD-0200' and call('a',series+'customer')['next']==201,
            'Manual mode preserves immutable automatic numbers and safely advances future matching floors')
    set_series('customer',config(2,'automatic','KD-{NR}',4,200),expected=409)
    set_series('customer',config(2,'automatic','KD-{NR}',4,201))
    require(make('a',None)['customer']['number']=='KD-0201','Reconfiguration never goes backwards')

    other_series=other+'/crm/number-series/'
    set_series('customer',config(0,'automatic','MAX-{NR}',12,999999999999),'b',prefix=other_series)
    require(make('b',None,path=other+'/crm/customers')['customer']['number']=='MAX-999999999999','Last representable number allocated exactly')
    make('b',None,path=other+'/crm/customers',expected=409)
    require(call('b',other_series+'customer')['next']==1000000000000 and call('b',other_series+'customer').get('example') is None,'Exhausted floor never wraps')
    set_series('customer',config(1,'manual','MAX-{NR}',12),'b',prefix=other_series)
    require(call('b',other_series+'customer')['next']==1000000000000,'Disabling automatic preserves exhausted floor')
    set_series('customer',config(2,'automatic','MAX-{NR}',12,1),'b',409,prefix=other_series)

    tid=root[1:]; mode=sql(f"SELECT count(*) FROM crm.customer_number_claim WHERE tenant_id='{tid}' AND customer_id='{legacy_id}'").stdout.strip()
    require(mode=='2','Actual database retains original and amended number as immutable claims')
    require(sql(f"SELECT count(*) FROM crm.property_create_receipt WHERE tenant_id='{tid}' AND request_id='{prop_req}'").stdout.strip()=='1',
            'Actual database contains one exact property creation receipt')

    return {'tenant':root,'customerRequest':req,'customerId':first['customer']['id'],'propertyRequest':prop_req,
            'propertyId':copies[0]['property']['id'],'propertyCustomerId':legacy_id,'customerNext':202,'propertyNext':7}
