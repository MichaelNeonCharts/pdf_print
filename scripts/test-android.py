"""Installs PDF View on a running Android emulator and uses it the way a person would.

    python scripts/test-android.py <apk> <folder for pictures>

Only for an emulator: it needs root for the pinch, and changes the volume and the screen rotation.
"""
import os, re, subprocess, sys, time
import xml.etree.ElementTree as ET

APK, OUT = sys.argv[1], sys.argv[2]
SAMPLES = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'samples')
PACKAGE = 'pdfprint.viewer'
VIEWER = PACKAGE + '/' + PACKAGE + '.ViewerActivity'
os.makedirs(OUT, exist_ok=True)
failures, passed, pictures = [], 0, 0


def adb(*args, check=True, binary=False):
    r = subprocess.run(['adb', *args], capture_output=True, timeout=90)
    if check and r.returncode:
        raise RuntimeError(f"adb {' '.join(args)}: code {r.returncode} {r.stderr.decode()} {r.stdout.decode()[-300:]}")
    return r.stdout if binary else r.stdout.decode('utf-8', 'replace').strip()


def shell(command, check=True):
    return adb('shell', command, check=check)


API = int(shell('getprop ro.build.version.sdk'))


def expect(what, ok, seen=''):
    global passed
    if ok:
        passed += 1
        print('  ok   ' + what, flush=True)
    else:
        failures.append(what)
        print(f'  FAIL {what}   {seen}', flush=True)
        picture('failed')


def picture(name):
    global pictures
    pictures += 1
    with open(os.path.join(OUT, f'api{API}-{pictures:02}-{name}.png'), 'wb') as f:
        f.write(adb('exec-out', 'screencap', '-p', binary=True))


def screen():
    """Every element on the screen, as (text, description, class, id, attributes, centre)."""
    for _ in range(6):
        out = shell('rm -f /sdcard/ui.xml; uiautomator dump /sdcard/ui.xml >/dev/null 2>&1; cat /sdcard/ui.xml', check=False)
        if out.startswith('<?xml'):
            found = []
            for n in ET.fromstring(out).iter('node'):
                a, b, c, d = map(int, re.findall(r'-?\d+', n.get('bounds')))
                found.append((n.get('text'), n.get('content-desc'), n.get('class'), n.get('resource-id'), n.attrib, ((a + c) // 2, (b + d) // 2)))
            return found
        time.sleep(1)
    raise RuntimeError('No picture of the screen: ' + out[:200])


def find(label, wait=12):
    """The centre of the element with this text, description or id (after the last slash)."""
    end = time.time() + wait
    while True:
        for text, desc, _, rid, _, at in screen():
            # Old Android versions show button texts in capitals.
            if label in (text, desc, rid.split('/')[-1]) or label.upper() == text:
                return at
        if time.time() > end:
            return None
        time.sleep(0.5)


def tap(label, wait=12):
    at = find(label, wait)
    if at is None:
        raise RuntimeError(f"'{label}' isn't on the screen: " + str([e[0] or e[1] for e in screen() if e[0] or e[1]]))
    shell(f'input tap {at[0]} {at[1]}')
    time.sleep(0.6)


def state(wait=0):
    """(page, pages, step, steps) from the description that screen readers get."""
    end = time.time() + wait
    while True:
        for e in screen():
            m = re.fullmatch(r'Page (\d+) of (\d+)(?:, step (\d+) of (\d+))?', e[1] or '')
            if m:
                return tuple(int(x) if x else 0 for x in m.groups())
        if time.time() > end:
            return None
        time.sleep(0.5)


def key(name, times=1):
    for _ in range(times):
        shell('input keyevent ' + name)
        time.sleep(0.35)


def size():
    for e in screen():
        if re.fullmatch(r'Page .*', e[1] or ''):
            return tuple(map(int, re.findall(r'-?\d+', e[4]['bounds'])))
    raise RuntimeError('The pages are not on the screen')


def tap_pages(part):
    a, b, c, d = size()
    shell(f'input tap {(a + c) // 2} {int(b + (d - b) * part)}')
    time.sleep(0.6)


def volume():
    """The volume of every kind of sound: which one the buttons change depends on the Android version."""
    return re.findall(r'(STREAM_\w+):.*?(Current:[^\n]*)', shell('dumpsys audio', check=False), re.S)


def media_id(name):
    out = shell(f"content query --uri content://media/external/file --projection _id:_data", check=False)
    m = re.search(r'_id=(\d+), _data=\S*/' + re.escape(name), out)
    return m and m.group(1)


def open_file(name, expect_pages=True):
    # As the ordinary adb user (2000), because Android ignores a permission to read that root passes on.
    shell(f'su 2000 am start -W -n {VIEWER} -a android.intent.action.VIEW -t application/pdf '
          f'-d content://media/external/file/{media_id(name)} -f 0x10008001')  # new task, clear task, may read
    if expect_pages:
        s = state(wait=25)
        if s is None:
            picture('not-open')
            raise RuntimeError(f'{name} did not open')
        time.sleep(1)
        return s


def pinch(outwards):
    """Two fingers, written straight to the emulator's touch screen."""
    info = shell('getevent -pl')
    device, limits = None, {}
    for block in info.split('add device')[1:]:
        if 'ABS_MT_POSITION_X' in block and 'ABS_MT_SLOT' in block:
            device = re.search(r'(/dev/input/event\d+)', block).group(1)
            limits = {k: int(v) for k, v in re.findall(r'(ABS_MT_POSITION_[XY])\s*:.*?max (\d+)', block)}
            break
    x = lambda f: int(limits['ABS_MT_POSITION_X'] * f)
    y = lambda f: int(limits['ABS_MT_POSITION_Y'] * f)
    lines, steps = [], 12
    ev = lambda t, c, v: lines.append(f'sendevent {device} {t} {c} {v}')
    for i in range(steps + 1):
        f = i / steps if outwards else 1 - i / steps
        spread = 0.06 + 0.14 * f
        for slot, sign in ((0, -1), (1, 1)):
            ev(3, 0x2f, slot)
            if i == 0:
                ev(3, 0x39, 100 + slot)
                ev(3, 0x3a, 50)
            ev(3, 0x35, x(0.5 + sign * spread))
            ev(3, 0x36, y(0.4 + sign * spread))
        if i == 0:
            ev(1, 0x14a, 1)
        ev(0, 0, 0)
    for slot in (0, 1):
        ev(3, 0x2f, slot)
        ev(3, 0x39, 4294967295 if API < 30 else -1)
    ev(1, 0x14a, 0)
    ev(0, 0, 0)
    path = os.path.join(OUT, 'pinch.sh')
    with open(path, 'w', newline='\n') as f:
        f.write('\n'.join(lines))
    adb('push', path, '/data/local/tmp/pinch.sh')
    shell('sh /data/local/tmp/pinch.sh')
    os.remove(path)
    time.sleep(1.5)


def group(title, test):
    print(title, flush=True)
    try:
        test()
    except Exception as ex:  # carry on with the next group
        expect(title, False, repr(ex))


def install():
    adb('root', check=False)
    # The phone's side of adb restarts for this. Until it has, a command can be cut off without a message.
    for _ in range(30):
        adb('wait-for-device')
        if 'uid=0' in shell('id', check=False):
            break
        time.sleep(1)
    print(' ', adb('install', '-r', APK).splitlines()[-1])
    asks = re.search(r'requested permissions:(.*?)(?:install permissions|User 0)', shell(f'dumpsys package {PACKAGE}'), re.S)
    expect('asks for no permissions', not asks or 'android.permission' not in asks.group(1), asks and asks.group(1))
    # The storage can come a little later than the home screen.
    for _ in range(30):
        if 'ready' in shell('touch /sdcard/Download/.test && echo ready', check=False):
            break
        time.sleep(2)
    for name in sorted(os.listdir(SAMPLES)):
        adb('push', os.path.join(SAMPLES, name), '/sdcard/Download/' + name)
    damaged = os.path.join(OUT, 'damaged.pdf')
    with open(damaged, 'w') as f:
        f.write('not a pdf at all')
    adb('push', damaged, '/sdcard/Download/damaged.pdf')
    os.remove(damaged)
    for name in [*os.listdir(SAMPLES), 'damaged.pdf']:
        shell(f'am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d file:///sdcard/Download/{name}', check=False)
    shell('settings put system accelerometer_rotation 0; settings put system user_rotation 0')
    time.sleep(3)
    found = shell("cmd package query-activities -a android.intent.action.VIEW -t application/pdf -d content://x/y" if API >= 28 else
                  "dumpsys package resolvers activity | grep -A3 application/pdf", check=False)
    expect('is offered when a PDF is tapped', PACKAGE in found, found[-300:])


def picker():
    shell(f'am start -W -n {PACKAGE}/{PACKAGE}.MainActivity')
    find('Open a PDF')
    picture('home')
    tap('Open a PDF')
    name = 'reading-columns-3-pages.pdf'
    if API < 28:
        # The chooser of old versions hides the emulator's own files, so this only checks that it opens
        # and that going back without a choice does no harm.
        expect('opens the file chooser', find('Show roots') is not None)
        for _ in range(3):
            key('BACK')
            if find('Open a PDF', wait=2):
                break
        expect('comes back without a choice', find('Open a PDF') is not None)
        return
    # In "Recent", perhaps further down, or else in Downloads.
    if find(name, wait=10) is None:
        shell('input swipe 540 1900 540 700 400')
        if find(name, wait=4) is None:
            tap('Show roots')
            tap('Downloads', wait=15)
            if find(name, wait=10) is None:
                shell('input swipe 540 1900 540 700 400')
    picture('picker')
    tap(name)
    s = state(wait=25)
    expect('opens a PDF from the file chooser', s == (1, 3, 0, 0), s)
    time.sleep(1.5)
    picture('page')


def columns():
    s = open_file('reading-columns-3-pages.pdf')
    before = volume()
    tap('Columns')
    s = state()
    expect('Columns starts at the first step', s and s[0] == 1 and s[2] == 1 and s[3] > 2, s)
    time.sleep(1)
    picture('columns-1')
    tap_pages(0.8)
    s2 = state()
    expect('a tap low on the page goes on', s2 == (1, 3, 2, s[3]), s2)
    picture('columns-2')
    key('VOLUME_DOWN')
    s3 = state()
    expect('volume down goes on', s3 == (1, 3, 3, s[3]), s3)
    picture('columns-3')
    key('VOLUME_UP')
    expect('volume up goes back', state() == s2, state())
    tap_pages(0.1)
    expect('a tap near the top goes back', state() == s, state())
    key('VOLUME_DOWN', s[3])
    s4 = state()
    expect('then comes the next page', s4 and s4[:3] == (2, 3, 1), s4)
    time.sleep(1)
    picture('columns-page-2')
    key('VOLUME_UP')
    expect('and back to the last step of the page before', state() == (1, 3, s[3], s[3]), state())
    expect('the volume stays the same', before and volume() == before, volume())
    a, b, c, d = size()
    shell(f'input swipe {(a + c) // 2} {int(d * 0.6)} {(a + c) // 2} {int(d * 0.75)} 300')
    time.sleep(1.5)
    expect('a swipe still moves the page', state()[2] == 0, state())
    key('VOLUME_DOWN')
    expect('and the next press finds the place again', state()[2] > 0 or state()[0] == 2, state())
    tap('Columns')
    expect('Columns switches off again', state()[2] == 0, state())


def jump():
    open_file('reading-columns-3-pages.pdf')
    tap('page')
    shell('input text 3')
    time.sleep(0.5)
    picture('go-to-page')
    tap('Go')
    time.sleep(0.8)
    expect('goes to page 3', state(wait=5)[:2] == (3, 3), state())
    tap('Columns')
    expect('says when there are no columns', find('note', wait=4) is not None)
    picture('no-columns')
    tap('More')
    picture('menu')
    tap('Number of columns')
    tap('2 columns')
    expect('splits the page into the chosen number', state()[3] >= 2 and find('note', wait=0) is None, state())


def switch_off():
    open_file('reading-columns-3-pages.pdf')
    tap('More')
    tap('Volume buttons turn pages')
    before, s = volume(), state()
    key('VOLUME_DOWN', 2)
    time.sleep(1)
    expect('switched off, the volume buttons change the volume', before and volume() != before, before)
    expect('and leave the page alone', state(wait=8) == s, state())
    open_file('booklet-test-5-pages.pdf')
    key('VOLUME_DOWN')
    expect('the choice is remembered', state(wait=8)[0] == 1, state())
    tap('More')
    tap('Volume buttons turn pages')
    key('VOLUME_DOWN')
    expect('switched on, they turn pages again', state()[0] == 2, state())


def vertical():
    open_file('reading-vertical-japanese-3-pages.pdf')
    tap('vertical')
    s = state()
    expect('Vertical starts at the first step', s and s[2] == 1 and s[3] > 1, s)
    time.sleep(1)
    picture('vertical-1')
    key('VOLUME_DOWN')
    expect('and moves on', state()[2] == 2, state())
    picture('vertical-2')
    pinch(outwards=True)
    t = state()
    expect('a pinch gives larger text and more steps', t and t[3] > s[3], t)
    picture('vertical-zoomed')


def book():
    open_file('reading-book-scan-8-pages.pdf')
    tap('Columns')
    seen = []
    for _ in range(12):
        seen.append(state())
        key('VOLUME_DOWN')
    expect('reads a scanned book side by side', len(set(seen)) == len(seen) and seen[-1][0] > 4, seen)
    picture('book')
    s = state()
    shell('settings put system user_rotation 1')
    time.sleep(3)
    t = state(wait=8)
    expect('turning the phone keeps the page', t and t[0] == s[0] and t[2] > 0, (s, t))
    picture('landscape')
    shell('settings put system user_rotation 0')
    time.sleep(3)
    expect('and turning it back does too', state(wait=8)[0] == s[0], state())


def bounds(name):
    """Left, top, right and bottom of the element with this id."""
    for e in screen():
        if e[3].split('/')[-1] == name:
            return tuple(map(int, re.findall(r'-?\d+', e[4]['bounds'])))


def turn(label):
    tap(label)
    time.sleep(2.5)
    a, b, c, d = size()
    return c - a > d - b  # sideways?


def upright_again():
    """Reading the screen (uiautomator) locks the whole emulator to the way it's turned, which no real phone does."""
    shell('settings put system user_rotation 0')


def turning():
    """The turn button, with Android's auto-rotate off, as it is for the whole of this test."""
    open_file('reading-columns-3-pages.pdf')
    upright = bounds('bar')
    expect('the turn button turns the page sideways', turn('Turn sideways'))
    picture('turned')
    sideways = bounds('bar')
    expect('with a slimmer bar', sideways[3] - sideways[1] < (upright[3] - upright[1]) * 0.8, (upright, sideways))
    time.sleep(3)
    expect('it stays sideways with auto-rotate off',
           shell('settings get system accelerometer_rotation') == '0' and find('Turn upright', wait=0) is not None)
    expect('and turns it back', not turn('Turn upright'))

    tap('Columns')
    key('VOLUME_DOWN', 2)
    s = state()
    expect('turns in the middle of a column', turn('Turn sideways'))
    t = state(wait=5)
    expect('on the same page, at a step', t[0] == s[0] and t[2] > 0, (s, t))
    picture('turned-columns')
    expect('and back to the same step', not turn('Turn upright') and state(wait=5) == s, (s, state()))
    turn('Turn sideways')
    key('VOLUME_DOWN')
    u = state()
    expect('volume down goes on sideways', u[2] == t[2] + 1 or u[0] == t[0] + 1, (t, u))
    tap_pages(0.8)
    v = state()
    expect('and so does a tap', v[2] == u[2] + 1 or v[0] == u[0] + 1, (u, v))
    key('VOLUME_UP', 2)
    expect('and both go back', state() == t, (t, state()))

    upright_again()
    open_file('reading-vertical-japanese-3-pages.pdf')
    expect('another PDF starts upright', find('Turn sideways', wait=5) is not None)
    tap('vertical')
    key('VOLUME_DOWN', 2)
    s = state()
    expect('turns in the middle of vertical text', turn('Turn sideways'))
    t = state(wait=5)
    expect('on the same page, at a step', t[0] == s[0] and t[2] > 0, (s, t))
    picture('turned-vertical')
    expect('and back to the same step', not turn('Turn upright') and state(wait=5) == s, (s, state()))


def narrow():
    """A phone 320 dp wide, the narrowest there is."""
    upright_again()
    shell('wm density 540')
    time.sleep(3)
    try:
        open_file('booklet-test-8-pages.pdf')
        picture('narrow')
        row = [bounds(name) for name in ('columns', 'vertical', 'page', 'turn', 'more')]
        width = bounds('bar')[2]
        expect('all five buttons fit a narrow phone side by side',
               None not in row and all(a[2] <= b[0] for a, b in zip(row, row[1:])) and row[-1][2] <= width, (row, width))
    finally:
        shell('wm density reset')
        time.sleep(3)


def zoom():
    open_file('reading-columns-3-pages.pdf')
    pinch(outwards=True)
    picture('pinched')
    a, b, c, d = size()
    for _ in range(2):
        shell(f'input swipe {(a + c) // 2} {int(d * 0.8)} {(a + c) // 2} {int(d * 0.2)} 120')
        time.sleep(1)
    s = state(wait=5)
    expect('swipes and flings after a pinch', s and s[2] == 0, s)
    picture('flung')
    tap('More')
    tap('Fit width')
    time.sleep(1)
    picture('fit-width')


def blocked():
    s = open_file('print-blocked-owner-password-is-owner-test.pdf')
    expect('opens a print-blocked PDF', s[1] == 5, s)
    picture('print-blocked')


def large():
    """The scanned book again, made 100 MB larger by a comment that every PDF reader has to load and skip."""
    with open(os.path.join(SAMPLES, 'reading-book-scan-8-pages.pdf'), 'rb') as f:
        pdf = f.read()
    path = os.path.join(OUT, 'large.pdf')
    with open(path, 'wb') as f:
        f.write(pdf + b'\n%' + b'x' * 100_000_000 + b'\n' + pdf[pdf.rindex(b'startxref'):])
    adb('push', path, '/sdcard/Download/large.pdf')
    os.remove(path)
    shell('am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d file:///sdcard/Download/large.pdf', check=False)
    time.sleep(3)
    began = time.time()
    s = open_file('large.pdf')
    expect('opens a 100 MB PDF', s[1] == 8, s)
    print(f'       in {time.time() - began:.0f} seconds here')
    tap('Columns')
    key('VOLUME_DOWN', 5)
    expect('and reads it', state(wait=8)[2] > 0, state())
    for line in shell(f'dumpsys meminfo {PACKAGE}', check=False).splitlines():
        if 'TOTAL' in line:
            print('       memory: ' + line.strip())
            break


def problems():
    for name, text in (('needs-password-to-open-test.pdf', 'password'), ('damaged.pdf', 'damaged')):
        open_file(name, expect_pages=False)
        shown = find("Can't open this PDF", wait=15) and any(text in (e[0] or '') for e in screen())
        expect(f'explains why {name} won\'t open', bool(shown))
        picture(text)
        tap('OK')
    shell(f'am start -W -n {PACKAGE}/{PACKAGE}.MainActivity')
    tap('About and licences')
    expect('shows the licences', find('PDF View 0.2.0') is not None)
    picture('about')


def saved_state():
    open_file('booklet-test-8-pages.pdf')
    key('VOLUME_DOWN', 3)
    s = state()
    shell('input keyevent HOME')
    time.sleep(2)
    shell(f'am kill {PACKAGE}')
    time.sleep(1)
    gone = not shell(f'pidof {PACKAGE}', check=False)
    shell('input keyevent APP_SWITCH')
    time.sleep(2)
    a = shell('wm size').split()[-1].split('x')
    shell(f'input tap {int(a[0]) // 2} {int(a[1]) // 2}')
    t = state(wait=20)
    expect('comes back to the same page after Android closed it', t and t[0] == s[0], (gone, s, t))


print(f'Android API {API}, {shell("wm size")}, {shell("wm density")}')
for title, test in (('Install', install), ('File chooser', picker), ('Columns', columns), ('Page number and manual columns', jump),
                    ('Volume switch', switch_off), ('Vertical Japanese', vertical), ('Scanned book and rotation', book),
                    ('Turn button', turning), ('Narrow phone', narrow),
                    ('Pinch and swipe', zoom), ('Print-blocked', blocked), ('Large file', large),
                    ('Files that can\'t open', problems), ('Coming back', saved_state)):
    group(title, test)

crash = shell('logcat -d -b crash', check=False)
expect('no crashes', PACKAGE not in crash, crash[-3000:])
print(shell('logcat -d -s PdfView:* AndroidRuntime:E | tail -20', check=False))
print(shell(f'dumpsys meminfo {PACKAGE} | grep -E "TOTAL|Graphics|Native Heap|Java Heap" | head -8', check=False))
print(f'API {API}: {passed} checks passed, {len(failures)} failed' + ''.join('\n  ' + f for f in failures))
sys.exit(1 if failures else 0)
