at listen 30 > $OUT/events4.txt &
LPID=$!
sleep 1
python3 - <<'PY' > $OUT/actions4.txt 2>&1
import sys, time
sys.path.insert(0, '/a11y')
import at, pyatspi
def by_role(role, n=0):
    found = [o for o in at.walk(at.app()) if o.getRoleName() == role]
    return found[n]
s = by_role('slider')
print('slider before', at.describe(s))
s.queryValue().currentValue = 80.0
time.sleep(1)
print('slider after set 80', at.describe(by_role('slider')))
a = by_role('slider').queryAction()
names = [a.getName(i) for i in range(a.nActions)]
a.doAction(names.index('increment'))
time.sleep(1)
print('slider after increment', at.describe(by_role('slider')))
sp = by_role('spin button')
a = sp.queryAction(); names = [a.getName(i) for i in range(a.nActions)]
a.doAction(names.index('increment'))
time.sleep(1.5)
print('stepper after increment', at.describe(by_role('spin button')))
b = by_role('spin button').queryValue()
b.currentValue = 20.0
time.sleep(1)
print('stepper after set 20', at.describe(by_role('spin button')))
rb = at.find('Option B')
print('radio B doAction(0)', rb.queryAction().getName(0), rb.queryAction().doAction(0))
time.sleep(1.5)
print('radio A', at.describe(at.find('Option A')))
print('radio B', at.describe(at.find('Option B')))
for o in at.walk(at.app()):
    if o.getRoleName() == 'label' and ('Slider' in (o.name or '') or 'Stepper' in (o.name or '')):
        print('label', at.describe(o))
PY
shot s4-after
wait $LPID
