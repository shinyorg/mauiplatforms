#!/usr/bin/env python3
"""Small AT-SPI client for the drawn Linux hosts: dump the tree, act on items, read/write text, find where items are, watch events.
APP (environment) names the app: SampleImpeller.Linux by default."""
import os, sys, time, threading
import gi
gi.require_version('Atspi', '2.0')
from gi.repository import Atspi, GLib
import pyatspi

APP = os.environ.get('APP', 'SampleImpeller.Linux')


def app():
    desktop = pyatspi.Registry.getDesktop(0)
    for i in range(desktop.childCount):
        a = desktop.getChildAtIndex(i)
        if a is not None and APP in (a.name or ''):
            return a
    names = [desktop.getChildAtIndex(i).name for i in range(desktop.childCount)]
    raise SystemExit('app not found; apps: %r' % names)


def describe(o):
    role = o.getRoleName()
    name = o.name or ''
    desc = o.description or ''
    states = o.getState().getStates()
    st = [pyatspi.stateToString(s) for s in states if s not in (pyatspi.STATE_VISIBLE, pyatspi.STATE_SHOWING, pyatspi.STATE_ENABLED, pyatspi.STATE_SENSITIVE)]
    parts = ['[%s]' % role]
    if name:
        parts.append('name=%r' % name)
    if desc:
        parts.append('desc=%r' % desc)
    try:
        c = o.queryComponent()
        e = c.getExtents(pyatspi.WINDOW_COORDS)
        parts.append('@%d,%d %dx%d' % (e.x, e.y, e.width, e.height))
    except Exception:
        pass
    try:
        v = o.queryValue()
        parts.append('value=%g [%g..%g]' % (v.currentValue, v.minimumValue, v.maximumValue))
    except Exception:
        pass
    try:
        t = o.queryText()
        parts.append('text=%r caret=%d' % (t.getText(0, -1), t.caretOffset))
    except Exception:
        pass
    try:
        a = o.queryAction()
        acts = [a.getName(i) for i in range(a.nActions)]
        if acts:
            parts.append('actions=%s' % ','.join(acts))
    except Exception:
        pass
    if st:
        parts.append('{%s}' % ' '.join(st))
    try:
        attrs = o.getAttributes()
        if attrs:
            parts.append(' '.join(a for a in attrs if not a.startswith('toolkit')))
    except Exception:
        pass
    return ' '.join(parts)


def dump(o, depth=0, maxdepth=99, out=None):
    line = '  ' * depth + describe(o)
    print(line)
    if depth >= maxdepth:
        return
    for i in range(o.childCount):
        c = o.getChildAtIndex(i)
        if c is not None:
            dump(c, depth + 1, maxdepth)


def walk(o):
    yield o
    for i in range(o.childCount):
        c = o.getChildAtIndex(i)
        if c is not None:
            yield from walk(c)


def find(name, role=None):
    for o in walk(app()):
        if (o.name or '') == name and (role is None or o.getRoleName() == role):
            return o
    raise SystemExit('not found: %r %r' % (name, role))


def main(argv):
    cmd = argv[1]
    if cmd == 'dump':
        dump(app(), maxdepth=int(argv[2]) if len(argv) > 2 else 99)
    elif cmd == 'do':  # do <name> [action index] [role]
        o = find(argv[2], argv[4] if len(argv) > 4 else None)
        a = o.queryAction()
        idx = int(argv[3]) if len(argv) > 3 else 0
        print('doAction(%d) %s on %s -> %s' % (idx, a.getName(idx), describe(o), a.doAction(idx)))
    elif cmd == 'doname':  # doname <name> <actionname>
        o = find(argv[2])
        a = o.queryAction()
        names = [a.getName(i) for i in range(a.nActions)]
        if argv[3] in names:
            print('doAction(%s) on %s -> %s' % (argv[3], describe(o), a.doAction(names.index(argv[3]))))
        else:
            print('no %s action on %s (already on screen)' % (argv[3], argv[2]))
    elif cmd == 'setvalue':
        o = find(argv[2])
        v = o.queryValue()
        v.currentValue = float(argv[3])
        print('set %s -> now %g' % (argv[2], v.currentValue))
    elif cmd == 'center':  # center <name> [role]: the item's middle in window coordinates (x y; GTK 4 reports no screen positions), for a pointer to press: the window sits at 0,0 in the kit's servers
        o = find(argv[2], argv[3] if len(argv) > 3 else None)
        e = o.queryComponent().getExtents(pyatspi.WINDOW_COORDS)
        print('%d %d' % (e.x + e.width // 2, e.y + e.height // 2))
    elif cmd == 'states':  # states <name>: the item's states, one line
        o = find(argv[2])
        print(' '.join(sorted(pyatspi.stateToString(s) for s in o.getState().getStates())))
    elif cmd == 'text':
        o = find(argv[2])
        t = o.queryText()
        print('text=%r chars=%d caret=%d' % (t.getText(0, -1), t.characterCount, t.caretOffset))
        for off in [0, 3]:
            for g, gn in [(pyatspi.TEXT_GRANULARITY_WORD, 'word'), (pyatspi.TEXT_GRANULARITY_LINE, 'line'), (pyatspi.TEXT_GRANULARITY_CHAR, 'char')]:
                try:
                    r = t.getStringAtOffset(off, g)
                    print('  %s at %d: %r' % (gn, off, tuple(r)))
                except Exception as ex:
                    print('  %s at %d: %s' % (gn, off, ex))
    elif cmd == 'settext':
        o = find(argv[2])
        e = o.queryEditableText()
        print('setTextContents -> %s' % e.setTextContents(argv[3]))
        time.sleep(0.5)
        print('now: %r' % o.queryText().getText(0, -1))
    elif cmd == 'inserttext':
        o = find(argv[2])
        e = o.queryEditableText()
        print('insertText -> %s' % e.insertText(int(argv[3]), argv[4], len(argv[4].encode())))
        time.sleep(0.5)
        print('now: %r' % o.queryText().getText(0, -1))
    elif cmd == 'setselection':
        o = find(argv[2])
        t = o.queryText()
        print('setSelection -> %s' % t.setSelection(0, int(argv[3]), int(argv[4])))
    elif cmd == 'listen':  # listen <seconds>
        secs = float(argv[2])
        def cb(e):
            src = e.source
            try:
                d = '[%s] %r' % (src.getRoleName(), src.name)
            except Exception:
                d = '?'
            print('EVENT %s %s detail=%s/%s any=%r' % (e.type, d, e.detail1, e.detail2, e.any_data if not hasattr(e.any_data, 'getRoleName') else 'obj'), flush=True)
        for t in ['object:state-changed:focused', 'focus:', 'object:text-changed', 'object:text-caret-moved',
                  'object:property-change:accessible-name', 'object:property-change:accessible-value',
                  'object:state-changed:checked', 'object:children-changed', 'object:announcement', 'object:value-changed']:
            pyatspi.Registry.registerEventListener(cb, t)
        GLib.timeout_add(int(secs * 1000), lambda: (pyatspi.Registry.stop(), False)[1])
        pyatspi.Registry.start()
    else:
        raise SystemExit('unknown command ' + cmd)


if __name__ == '__main__':
    main(sys.argv)
