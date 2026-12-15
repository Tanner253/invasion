#!/usr/bin/env python3
"""INVASION rebrand of the game's strings: SWARMED's zombie wording replaced in the code and in all ten tables.

    python -I Tools/lang/invasion/rebrand.py

Each entry is (old English or None for a new string, new English, translations). The old string is replaced as a
quoted literal in Assets/Scripts/*.cs; in every Assets/Resources/Lang/<code>.json the old key is dropped and the
new one added. Counts ("one|other") carry a list of forms per language (Tools/lang/extract.py FORMS). The robots'
names (Drone, Zapper, Ironclad, Mooner, Whale, Rugger, Uplink) and GRIDMIND are proper names: Latin
letters in every language, like the game's name. Run once; a second run finds nothing left to replace.
"""
import json
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
CODES = ['ru', 'es', 'pt', 'de', 'fr', 'tr', 'pl', 'zh', 'ja', 'ko']

E = []


def add(old, new, **tr):
    assert set(tr) == set(CODES), (new, set(CODES) - set(tr))
    E.append((old, new, tr))


add("Infected on the pad", "Machines on the pad",
    ru="Машины на площадке", es="Máquinas en la pista", pt="Máquinas no heliponto", de="Maschinen auf dem Platz",
    fr="Des machines sur l'aire", tr="Pistte makineler var", pl="Maszyny na lądowisku", zh="停机坪上有机器",
    ja="パッド上にマシン", ko="착륙장에 기계가 있습니다")
add("Infected in the way", "Machines in the way",
    ru="Мешают машины", es="Máquinas en el camino", pt="Máquinas no caminho", de="Maschinen im Weg",
    fr="Des machines gênent", tr="Yolda makineler var", pl="Maszyny blokują", zh="机器挡路",
    ja="マシンが邪魔です", ko="기계가 길을 막고 있습니다")
add("A wall the horde must chew through. Your troops fire over it. Drag to draw a line.",
    "A wall the machines must tear through. Your troops fire over it, and it takes laser fire meant for them. Drag to draw a line.",
    ru="Стена, которую машинам придётся проламывать. Ваши бойцы стреляют поверх неё, а она принимает на себя лазерный огонь. Протяните, чтобы провести линию.",
    es="Un muro que las máquinas deben derribar. Tus tropas disparan por encima y recibe el fuego láser dirigido a ellas. Arrastra para trazar una línea.",
    pt="Um muro que as máquinas precisam derrubar. Suas tropas atiram por cima dele, e ele absorve o fogo laser destinado a elas. Arraste para traçar uma linha.",
    de="Eine Mauer, durch die sich die Maschinen reißen müssen. Deine Truppen feuern darüber, und sie fängt Laserfeuer ab, das ihnen gilt. Ziehen, um eine Linie zu legen.",
    fr="Un mur que les machines doivent percer. Vos troupes tirent par-dessus, et il encaisse les tirs laser qui leur sont destinés. Faites glisser pour tracer une ligne.",
    tr="Makinelerin yıkıp geçmesi gereken bir duvar. Birlikleriniz üzerinden ateş eder; onlara gelen lazer ateşini de üstlenir. Bir hat çizmek için sürükleyin.",
    pl="Mur, który maszyny muszą rozerwać. Twoje oddziały strzelają nad nim, a on przyjmuje ogień laserowy wymierzony w nie. Przeciągnij, by wyznaczyć linię.",
    zh="机器必须撕开的墙。你的部队隔墙射击，它还会替他们挡下激光。拖动以画出一道线。",
    ja="マシンが突き破らねばならない壁。部隊はその上から撃ち、部隊を狙うレーザーを受け止めます。ドラッグで線を引きます。",
    ko="기계가 뚫고 지나가야 하는 벽입니다. 아군은 그 너머로 사격하고, 벽은 아군을 노린 레이저를 대신 받습니다. 드래그해 선을 그리세요.")
add("Concrete blocks. Nearly four times as strong as sandbags, and what holds a brute. Needs an Armory. Drag to draw a line.",
    "Concrete blocks. Nearly four times as strong as sandbags, and what holds a Whale mech. Needs an Armory. Drag to draw a line.",
    ru="Бетонные блоки. Почти вчетверо прочнее мешков с песком — то, что держит мех Whale. Нужен арсенал. Протяните, чтобы провести линию.",
    es="Bloques de hormigón. Casi cuatro veces más resistentes que los sacos terreros: lo que detiene a un mech Whale. Requiere un arsenal. Arrastra para trazar una línea.",
    pt="Blocos de concreto. Quase quatro vezes mais resistentes que sacos de areia: o que segura um mech Whale. Requer um arsenal. Arraste para traçar uma linha.",
    de="Betonblöcke. Fast viermal so stark wie Sandsäcke und das, was einen Whale-Mech aufhält. Braucht eine Waffenkammer. Ziehen, um eine Linie zu legen.",
    fr="Blocs de béton. Près de quatre fois plus solides que les sacs de sable, et de quoi arrêter un mécha Whale. Nécessite une armurerie. Faites glisser pour tracer une ligne.",
    tr="Beton bloklar. Kum torbasından neredeyse dört kat sağlam; bir Whale robotunu durduran budur. Cephanelik gerekir. Bir hat çizmek için sürükleyin.",
    pl="Bloki betonowe. Niemal cztery razy mocniejsze niż worki z piaskiem — to one zatrzymują mecha Whale. Wymaga zbrojowni. Przeciągnij, by wyznaczyć linię.",
    zh="混凝土块。强度约为沙袋的四倍，能挡住 Whale 机甲。需要军械库。拖动以画出一道线。",
    ja="コンクリートブロック。土のうの約4倍の強度で、Whale メカを食い止めます。武器庫が必要。ドラッグで線を引きます。",
    ko="콘크리트 블록입니다. 모래주머니보다 거의 네 배 튼튼하며 Whale 메크를 막아냅니다. 무기고가 필요합니다. 드래그해 선을 그리세요.")
add("BRUTES", "WHALES", ru="WHALE", es="WHALES", pt="WHALES", de="WHALES", fr="WHALES", tr="WHALE'LER", pl="WHALE", zh="WHALE 机甲", ja="WHALE", ko="WHALE")
add("BLOATERS", "RUGGERS", ru="RUGGER", es="RUGGERS", pt="RUGGERS", de="RUGGER", fr="RUGGERS", tr="RUGGER'LAR", pl="RUGGERY", zh="RUGGER 自爆机", ja="RUGGER", ko="RUGGER")
add("SCREAMERS", "UPLINKS", ru="UPLINK", es="UPLINKS", pt="UPLINKS", de="UPLINKS", fr="UPLINKS", tr="UPLINK'LER", pl="UPLINKI", zh="UPLINK 中继机", ja="UPLINK", ko="UPLINK")
add("THE DEAD RISE", "REBOOT", ru="ПЕРЕЗАГРУЗКА", es="REINICIO", pt="REINICIALIZAÇÃO", de="NEUSTART", fr="REDÉMARRAGE", tr="YENİDEN BAŞLATMA", pl="RESTART", zh="重启", ja="再起動", ko="재부팅")
add("A pack of brutes leads them. Heavy weapons, or fall back.", "A pack of Whale mechs leads them. Heavy weapons, or fall back.",
    ru="Их ведёт стая мехов Whale. Тяжёлое оружие — или отходите.", es="Una manada de mechs Whale los encabeza. Armas pesadas, o retirada.",
    pt="Um bando de mechs Whale vem na frente. Armas pesadas, ou recuem.", de="Ein Rudel Whale-Mechs führt sie an. Schwere Waffen, oder zurückfallen.",
    fr="Une meute de méchas Whale les mène. Armes lourdes, ou repli.", tr="Onlara bir sürü Whale robotu önderlik ediyor. Ağır silahlar, ya da geri çekilin.",
    pl="Prowadzi je stado mechów Whale. Ciężka broń albo odwrót.", zh="一群 Whale 机甲打头阵。上重武器，或者后撤。",
    ja="Whale メカの群れが先導している。重火器か、後退だ。", ko="Whale 메크 무리가 앞장섭니다. 중화기를 쓰거나 후퇴하세요.")
add("Bloaters in the crowd. Shoot them before they reach your line.", "Ruggers in the crowd: they blow up. Shoot them before they reach your line.",
    ru="В толпе Rugger: они взрываются. Стреляйте, пока они не дошли до линии.", es="Ruggers entre la multitud: explotan. Dispárales antes de que lleguen a tu línea.",
    pt="Ruggers na multidão: eles explodem. Atire antes que alcancem sua linha.", de="Rugger in der Menge: sie explodieren. Erschieß sie, bevor sie deine Linie erreichen.",
    fr="Des Ruggers dans la foule : ils explosent. Abattez-les avant qu'ils n'atteignent votre ligne.", tr="Kalabalıkta Rugger'lar var: patlarlar. Hattınıza varmadan vurun.",
    pl="W tłumie są Ruggery: wybuchają. Zestrzel je, zanim dotrą do linii.", zh="人群中有 Rugger：它们会爆炸。在它们抵达防线前击毁。",
    ja="群れに Rugger がいる。爆発するぞ。防衛線に届く前に撃て。", ko="무리 속에 Rugger가 있습니다. 폭발합니다. 방어선에 닿기 전에 쏘세요.")
add("Screamers drive the rest on. Kill them first.", "Uplinks overclock the machines round them. Kill them first.",
    ru="Uplink разгоняют машины вокруг себя. Уничтожайте их первыми.", es="Los Uplinks sobreaceleran a las máquinas cercanas. Elimínalos primero.",
    pt="Os Uplinks aceleram as máquinas ao redor. Elimine-os primeiro.", de="Uplinks übertakten die Maschinen um sich. Schalte sie zuerst aus.",
    fr="Les Uplinks surcadencent les machines autour d'eux. Éliminez-les en premier.", tr="Uplink'ler çevrelerindeki makineleri hızlandırır. Önce onları yok edin.",
    pl="Uplinki podkręcają maszyny wokół siebie. Zniszcz je najpierw.", zh="Uplink 会让周围的机器超频。先干掉它们。",
    ja="Uplink は周囲のマシンをオーバークロックする。先に倒せ。", ko="Uplink는 주변 기계를 오버클럭합니다. 먼저 처치하세요.")
add("Night: everyone sees less, and they are hungry.", "Night: you see less. Their sensors do not.",
    ru="Ночь: вы видите хуже. Их датчики — нет.", es="Noche: ves menos. Sus sensores no.", pt="Noite: você vê menos. Os sensores deles, não.",
    de="Nacht: Du siehst weniger. Ihre Sensoren nicht.", fr="Nuit : vous voyez moins. Leurs capteurs, non.", tr="Gece: daha az görürsünüz. Onların sensörleri değil.",
    pl="Noc: widzisz mniej. Ich czujniki nie.", zh="夜晚：你看得更少。它们的传感器不会。", ja="夜：視界が落ちる。奴らのセンサーは落ちない。", ko="밤: 시야가 줄어듭니다. 그들의 센서는 아닙니다.")
add("Anyone who falls this wave gets back up.", "Anyone who falls this wave is rebuilt as a machine.",
    ru="Каждый павший в этой волне будет перестроен в машину.", es="Quien caiga en esta oleada será reconstruido como máquina.",
    pt="Quem cair nesta onda será reconstruído como máquina.", de="Wer in dieser Welle fällt, wird zur Maschine umgebaut.",
    fr="Quiconque tombe pendant cette vague est reconstruit en machine.", tr="Bu dalgada düşen herkes makine olarak yeniden inşa edilir.",
    pl="Każdy, kto padnie w tej fali, zostanie przebudowany w maszynę.", zh="本波倒下的人都会被改造成机器。",
    ja="このウェーブで倒れた者はマシンに作り変えられる。", ko="이번 웨이브에 쓰러진 자는 기계로 재조립됩니다.")
add("Spitters next wave: they throw over walls. Snipers pick them off.", "Mooners next wave: heavy lasers from 26 m. Snipers pick them off.",
    ru="В следующей волне Mooner: тяжёлые лазеры с 26 м. Снайперы снимают их.", es="Mooners en la próxima oleada: láseres pesados desde 26 m. Los francotiradores los eliminan.",
    pt="Mooners na próxima onda: lasers pesados a 26 m. Atiradores os derrubam.", de="Nächste Welle Mooner: schwere Laser aus 26 m. Scharfschützen holen sie raus.",
    fr="Mooners à la prochaine vague : lasers lourds à 26 m. Les tireurs d'élite les abattent.", tr="Sonraki dalgada Mooner'lar: 26 m'den ağır lazerler. Keskin nişancılar onları avlar.",
    pl="W następnej fali Moonery: ciężkie lasery z 26 m. Snajperzy je zdejmą.", zh="下一波有 Mooner：26 米外的重型激光。狙击手可以点掉它们。",
    ja="次のウェーブは Mooner：26 m から重レーザー。狙撃兵で仕留めろ。", ko="다음 웨이브에 Mooner: 26 m에서 중레이저를 쏩니다. 저격수로 제거하세요.")
add("Brutes next wave: they lead the pushes and break walls.", "Whale mechs next wave: they lead the pushes and break walls.",
    ru="В следующей волне мехи Whale: они ведут натиск и ломают стены.", es="Mechs Whale en la próxima oleada: encabezan los avances y rompen muros.",
    pt="Mechs Whale na próxima onda: lideram os avanços e derrubam muros.", de="Nächste Welle Whale-Mechs: sie führen die Vorstöße an und brechen Mauern.",
    fr="Méchas Whale à la prochaine vague : ils mènent les poussées et brisent les murs.", tr="Sonraki dalgada Whale robotları: saldırılara önderlik eder, duvarları yıkarlar.",
    pl="W następnej fali mechy Whale: prowadzą natarcia i łamią mury.", zh="下一波有 Whale 机甲：它们带头冲锋并破墙。",
    ja="次のウェーブは Whale メカ：突撃を率いて壁を壊す。", ko="다음 웨이브에 Whale 메크: 돌격을 이끌고 벽을 부숩니다.")
add("Spitters stand off and throw stones over your walls at men in the open and at MG nests. Snipers pick them out first; men on a roof take far less.",
    "Mooners stand off at 26 m and fire heavy beams at men, MG nests and helicopters. Snipers pick them out first; walls and roofs take part of the fire.",
    ru="Mooner держатся в 26 м и бьют тяжёлыми лучами по бойцам, пулемётным гнёздам и вертолётам. Снайперы снимают их первыми; стены и крыши принимают часть огня.",
    es="Los Mooners se quedan a 26 m y disparan rayos pesados a tus hombres, nidos de ametralladora y helicópteros. Los francotiradores los eliminan primero; muros y azoteas absorben parte del fuego.",
    pt="Os Mooners ficam a 26 m e disparam raios pesados contra homens, ninhos de metralhadora e helicópteros. Atiradores os derrubam primeiro; muros e telhados absorvem parte do fogo.",
    de="Mooner bleiben auf 26 m und feuern schwere Strahlen auf Männer, MG-Nester und Hubschrauber. Scharfschützen holen sie zuerst raus; Mauern und Dächer fangen einen Teil des Feuers ab.",
    fr="Les Mooners restent à 26 m et tirent des rayons lourds sur les hommes, les nids de mitrailleuse et les hélicoptères. Les tireurs d'élite les abattent d'abord ; murs et toits encaissent une partie des tirs.",
    tr="Mooner'lar 26 m'de durup askerlere, makineli yuvalarına ve helikopterlere ağır ışın atar. Keskin nişancılar önce onları vurur; duvarlar ve çatılar ateşin bir kısmını karşılar.",
    pl="Moonery stają 26 m dalej i strzelają ciężkimi wiązkami w ludzi, gniazda KM i śmigłowce. Snajperzy zdejmują je najpierw; mury i dachy przyjmują część ognia.",
    zh="Mooner 停在 26 米外，用重型光束攻击士兵、机枪巢和直升机。先让狙击手点掉它们；墙和屋顶能挡下部分火力。",
    ja="Mooner は 26 m 先に留まり、兵士・機関銃座・ヘリに重ビームを撃つ。狙撃兵で先に仕留めろ。壁と屋上が攻撃の一部を受け止める。",
    ko="Mooner는 26 m 거리에 멈춰 병사, 기관총 진지, 헬기에 중빔을 쏩니다. 저격수로 먼저 제거하세요. 벽과 지붕이 사격의 일부를 막아 줍니다.")
add("Brutes now lead each push and break sandbags in a few blows. Grenadiers and snipers kill them on the way in; barriers (Armory) hold them; a second wall buys time.",
    "Whale mechs now lead each push and break sandbags in a few blows. Grenadiers and snipers kill them on the way in; barriers (Armory) hold them; a second wall buys time.",
    ru="Теперь каждый натиск ведут мехи Whale; мешки с песком они ломают за несколько ударов. Гранатомётчики и снайперы убивают их на подходе; бетонные блоки (арсенал) их держат; вторая стена даёт время.",
    es="Ahora los mechs Whale encabezan cada avance y rompen sacos terreros en pocos golpes. Granaderos y francotiradores los abaten al acercarse; las barreras (arsenal) los contienen; un segundo muro da tiempo.",
    pt="Agora os mechs Whale lideram cada avanço e quebram sacos de areia em poucos golpes. Granadeiros e atiradores os abatem na chegada; barreiras (arsenal) os seguram; um segundo muro ganha tempo.",
    de="Whale-Mechs führen jetzt jeden Vorstoß an und brechen Sandsäcke mit wenigen Schlägen. Grenadiere und Scharfschützen erledigen sie im Anmarsch; Betonsperren (Waffenkammer) halten sie; eine zweite Mauer verschafft Zeit.",
    fr="Les méchas Whale mènent désormais chaque poussée et brisent les sacs de sable en quelques coups. Grenadiers et tireurs d'élite les abattent à l'approche ; les barrières (armurerie) les retiennent ; un second mur fait gagner du temps.",
    tr="Artık her saldırıya Whale robotları önderlik ediyor ve kum torbalarını birkaç darbede yıkıyor. Bombacılar ve keskin nişancılar onları yolda öldürür; beton bariyerler (cephanelik) onları tutar; ikinci bir duvar zaman kazandırır.",
    pl="Teraz każde natarcie prowadzą mechy Whale, które łamią worki z piaskiem w kilku ciosach. Granatnicy i snajperzy zabijają je w drodze; zapory (zbrojownia) je zatrzymują; drugi mur daje czas.",
    zh="现在每次冲锋都由 Whale 机甲带头，几下就能砸破沙袋。掷弹兵和狙击手在路上消灭它们；水泥路障（军械库）能挡住它们；第二道墙能争取时间。",
    ja="Whale メカが各突撃を率い、数撃で土のうを壊す。擲弾兵と狙撃兵で接近中に倒せ。コンクリート障壁（武器庫）で止められる。二重の壁は時間を稼ぐ。",
    ko="이제 Whale 메크가 매 돌격을 이끌며 몇 번 만에 모래주머니를 부숩니다. 척탄병과 저격수로 접근 중에 처치하세요. 콘크리트 방벽(무기고)이 막아 주고, 두 번째 벽은 시간을 벌어 줍니다.")
add("Horde from the {0} in 10 seconds, brutes leading", "Machines from the {0} in 10 seconds, Whales leading",
    ru="Машины с направления {0} через 10 секунд, впереди Whale", es="Máquinas desde el {0} en 10 segundos, con Whales al frente",
    pt="Máquinas vindo do {0} em 10 segundos, Whales na frente", de="Maschinen aus dem {0} in 10 Sekunden, Whales vorneweg",
    fr="Machines depuis le {0} dans 10 secondes, Whales en tête", tr="10 saniye içinde {0} yönünden makineler, önde Whale'ler",
    pl="Maszyny od strony: {0} za 10 sekund, na czele Whale", zh="10 秒后机器从{0}方来袭，Whale 打头", ja="10秒後に{0}からマシン、先頭は Whale", ko="10초 후 {0}쪽에서 기계, 선두는 Whale")
add("Horde from the {0} in 10 seconds", "Machines from the {0} in 10 seconds",
    ru="Машины с направления {0} через 10 секунд", es="Máquinas desde el {0} en 10 segundos", pt="Máquinas vindo do {0} em 10 segundos",
    de="Maschinen aus dem {0} in 10 Sekunden", fr="Machines depuis le {0} dans 10 secondes", tr="10 saniye içinde {0} yönünden makineler",
    pl="Maszyny od strony: {0} za 10 sekund", zh="10 秒后机器从{0}方来袭", ja="10秒後に{0}からマシン", ko="10초 후 {0}쪽에서 기계")
add("Infected inside! They are coming out", "Machines inside! They are coming out",
    ru="Внутри машины! Они выходят", es="¡Máquinas dentro! Están saliendo", pt="Máquinas lá dentro! Estão saindo", de="Maschinen drinnen! Sie kommen raus",
    fr="Des machines à l'intérieur ! Elles sortent", tr="İçeride makineler var! Dışarı çıkıyorlar", pl="Maszyny w środku! Wychodzą",
    zh="里面有机器！它们出来了", ja="中にマシンがいる！出てくるぞ", ko="안에 기계가 있습니다! 나오고 있습니다")
add("INFECTED", "MACHINES", ru="МАШИНЫ", es="MÁQUINAS", pt="MÁQUINAS", de="MASCHINEN", fr="MACHINES", tr="MAKİNELER", pl="MASZYNY", zh="机器", ja="マシン", ko="기계")
add("A fallen soldier has risen", "A fallen soldier was rebuilt as a machine",
    ru="Павшего бойца перестроили в машину", es="Un soldado caído fue reconstruido como máquina", pt="Um soldado caído foi reconstruído como máquina",
    de="Ein gefallener Soldat wurde zur Maschine umgebaut", fr="Un soldat tombé a été reconstruit en machine", tr="Düşen bir asker makine olarak yeniden inşa edildi",
    pl="Poległego żołnierza przebudowano w maszynę", zh="一名阵亡士兵被改造成了机器", ja="倒れた兵士がマシンに作り変えられた", ko="쓰러진 병사가 기계로 재조립되었습니다")
add("RISEN", "REBUILT", ru="ПЕРЕСТРОЕН", es="RECONSTRUIDO", pt="RECONSTRUÍDO", de="UMGEBAUT", fr="RECONSTRUIT", tr="YENİDEN İNŞA", pl="PRZEBUDOWANY", zh="已改造", ja="改造済み", ko="재조립됨")
add("infected within 15 m", "machines within 15 m",
    ru="машины в пределах 15 м", es="máquinas a menos de 15 m", pt="máquinas a menos de 15 m", de="Maschinen innerhalb 15 m", fr="machines à moins de 15 m",
    tr="15 m içinde makineler", pl="maszyny w promieniu 15 m", zh="15 米内有机器", ja="15 m 以内にマシン", ko="15 m 안에 기계")
add("Too many infected close by to set charges: clear 15 m round it", "Too many machines close by to set charges: clear 15 m round it",
    ru="Слишком много машин рядом, чтобы заложить заряды: зачистите 15 м вокруг", es="Demasiadas máquinas cerca para poner cargas: despeja 15 m alrededor",
    pt="Máquinas demais por perto para armar cargas: limpe 15 m ao redor", de="Zu viele Maschinen in der Nähe für Sprengladungen: räume 15 m drum herum",
    fr="Trop de machines à proximité pour poser des charges : dégagez 15 m autour", tr="Patlayıcı kurmak için yakında çok fazla makine var: çevresindeki 15 m'yi temizleyin",
    pl="Za dużo maszyn w pobliżu, by podłożyć ładunki: oczyść 15 m wokół", zh="附近机器太多，无法安放炸药：清空周围 15 米", ja="近くにマシンが多すぎて爆薬を仕掛けられない：周囲 15 m を排除せよ", ko="근처에 기계가 너무 많아 폭약을 설치할 수 없습니다: 주변 15 m를 정리하세요")
add("Rifle and machine-gun hits set the infected burning for a second.", "Rifle and machine-gun hits set machines burning for a second.",
    ru="Попадания винтовок и пулемётов поджигают машины на секунду.", es="Los impactos de fusil y ametralladora incendian a las máquinas durante un segundo.",
    pt="Acertos de fuzil e metralhadora incendeiam as máquinas por um segundo.", de="Gewehr- und MG-Treffer setzen Maschinen für eine Sekunde in Brand.",
    fr="Les impacts de fusil et de mitrailleuse enflamment les machines une seconde.", tr="Tüfek ve makineli tüfek isabetleri makineleri bir saniye yakar.",
    pl="Trafienia z karabinów i KM podpalają maszyny na sekundę.", zh="步枪和机枪命中会让机器燃烧一秒。", ja="小銃と機関銃の命中がマシンを1秒間燃やす。", ko="소총과 기관총 명중이 기계를 1초간 불태웁니다.")
add("Rifle, machine-gun and sniper rounds go through armour: full damage to the armoured infected, and 25% more to brutes.",
    "Rifle, machine-gun and sniper rounds go through armour: full damage to Ironclads, and 25% more to Whale mechs.",
    ru="Пули винтовок, пулемётов и снайперов пробивают броню: полный урон по Ironclad и на 25% больше по мехам Whale.",
    es="Las balas de fusil, ametralladora y francotirador atraviesan blindaje: daño completo a los Ironclad y un 25% más a los mechs Whale.",
    pt="Balas de fuzil, metralhadora e atirador atravessam blindagem: dano total aos Ironclads e 25% a mais aos mechs Whale.",
    de="Gewehr-, MG- und Scharfschützengeschosse durchschlagen Panzerung: voller Schaden an Ironclads und 25% mehr an Whale-Mechs.",
    fr="Les balles de fusil, de mitrailleuse et de tireur d'élite percent le blindage : dégâts complets aux Ironclads, et 25 % de plus aux méchas Whale.",
    tr="Tüfek, makineli tüfek ve keskin nişancı mermileri zırhı deler: Ironclad'lara tam hasar, Whale robotlarına %25 fazla.",
    pl="Pociski karabinów, KM i snajperów przebijają pancerz: pełne obrażenia Ironclad i 25% więcej mechom Whale.",
    zh="步枪、机枪和狙击弹可穿甲：对 Ironclad 造成全额伤害，对 Whale 机甲多 25%。",
    ja="小銃・機関銃・狙撃の弾が装甲を貫く：Ironclad に全ダメージ、Whale メカに25%増し。",
    ko="소총, 기관총, 저격 탄이 장갑을 관통합니다: Ironclad에 전체 피해, Whale 메크에 25% 추가.")
add("BRUTE DOWN", "WHALE DOWN", ru="WHALE ПОВЕРЖЕН", es="WHALE ABATIDO", pt="WHALE ABATIDO", de="WHALE ERLEDIGT", fr="WHALE À TERRE", tr="WHALE DÜŞTÜ", pl="WHALE ZNISZCZONY", zh="WHALE 已击毁", ja="WHALE 撃破", ko="WHALE 격파")
add("BRUTES STOPPED", "WHALES STOPPED", ru="WHALE ОСТАНОВЛЕНЫ", es="WHALES DETENIDOS", pt="WHALES DETIDOS", de="WHALES GESTOPPT", fr="WHALES STOPPÉS", tr="WHALE'LER DURDURULDU", pl="WHALE ZATRZYMANE", zh="拦下 WHALE", ja="WHALE 阻止", ko="WHALE 저지")
add("Overrun from the {1}: {0} infected at the post.|Overrun from the {1}: {0} infected at the post.",
    "Overrun from the {1}: {0} machine at the post.|Overrun from the {1}: {0} machines at the post.",
    ru=["Прорыв, направление {1}: у КП {0} машина.", "Прорыв, направление {1}: у КП {0} машины.", "Прорыв, направление {1}: у КП {0} машин."],
    es=["Arrollados desde el {1}: {0} máquina en el puesto.", "Arrollados desde el {1}: {0} máquinas en el puesto."],
    pt=["Invadidos pelo {1}: {0} máquina no posto.", "Invadidos pelo {1}: {0} máquinas no posto."],
    de=["Überrannt aus dem {1}: {0} Maschine am Stand.", "Überrannt aus dem {1}: {0} Maschinen am Stand."],
    fr=["Submergés par le {1} : {0} machine au PC.", "Submergés par le {1} : {0} machines au PC."],
    tr=["{1} yönünden yarıldı: KM'de {0} makine."],
    pl=["Przełamanie od strony: {1}, {0} maszyna przy stanowisku.", "Przełamanie od strony: {1}, {0} maszyny przy stanowisku.", "Przełamanie od strony: {1}, {0} maszyn przy stanowisku."],
    zh=["{1}方被突破：指挥所有 {0} 台机器。"], ja=["{1}から制圧：指揮所にマシン{0}体。"], ko=["{1}쪽 돌파: 지휘소에 기계 {0}대."])
add("Overrun from the {1} and {2}: {0} infected at the post.|Overrun from the {1} and {2}: {0} infected at the post.",
    "Overrun from the {1} and {2}: {0} machine at the post.|Overrun from the {1} and {2}: {0} machines at the post.",
    ru=["Прорыв, направления {1} и {2}: у КП {0} машина.", "Прорыв, направления {1} и {2}: у КП {0} машины.", "Прорыв, направления {1} и {2}: у КП {0} машин."],
    es=["Arrollados desde el {1} y el {2}: {0} máquina en el puesto.", "Arrollados desde el {1} y el {2}: {0} máquinas en el puesto."],
    pt=["Invadidos pelo {1} e pelo {2}: {0} máquina no posto.", "Invadidos pelo {1} e pelo {2}: {0} máquinas no posto."],
    de=["Überrannt aus dem {1} und {2}: {0} Maschine am Stand.", "Überrannt aus dem {1} und {2}: {0} Maschinen am Stand."],
    fr=["Submergés par le {1} et le {2} : {0} machine au PC.", "Submergés par le {1} et le {2} : {0} machines au PC."],
    tr=["{1} ve {2} yönünden yarıldı: KM'de {0} makine."],
    pl=["Przełamanie od stron: {1} i {2}, {0} maszyna przy stanowisku.", "Przełamanie od stron: {1} i {2}, {0} maszyny przy stanowisku.", "Przełamanie od stron: {1} i {2}, {0} maszyn przy stanowisku."],
    zh=["{1}方和{2}方被突破：指挥所有 {0} 台机器。"], ja=["{1}と{2}から制圧：指揮所にマシン{0}体。"], ko=["{1}쪽과 {2}쪽 돌파: 지휘소에 기계 {0}대."])
add("Overrun from every side: {0} infected at the post.|Overrun from every side: {0} infected at the post.",
    "Overrun from every side: {0} machine at the post.|Overrun from every side: {0} machines at the post.",
    ru=["Прорыв со всех сторон: у КП {0} машина.", "Прорыв со всех сторон: у КП {0} машины.", "Прорыв со всех сторон: у КП {0} машин."],
    es=["Arrollados por todos lados: {0} máquina en el puesto.", "Arrollados por todos lados: {0} máquinas en el puesto."],
    pt=["Invadidos por todos os lados: {0} máquina no posto.", "Invadidos por todos os lados: {0} máquinas no posto."],
    de=["Von allen Seiten überrannt: {0} Maschine am Stand.", "Von allen Seiten überrannt: {0} Maschinen am Stand."],
    fr=["Submergés de tous côtés : {0} machine au PC.", "Submergés de tous côtés : {0} machines au PC."],
    tr=["Her yönden yarıldı: KM'de {0} makine."],
    pl=["Przełamanie ze wszystkich stron: {0} maszyna przy stanowisku.", "Przełamanie ze wszystkich stron: {0} maszyny przy stanowisku.", "Przełamanie ze wszystkich stron: {0} maszyn przy stanowisku."],
    zh=["四面被突破：指挥所有 {0} 台机器。"], ja=["全方位から制圧：指揮所にマシン{0}体。"], ko=["사방에서 돌파: 지휘소에 기계 {0}대."])
add("BLOODBATH", "SCRAPYARD", ru="СВАЛКА МЕТАЛЛОЛОМА", es="DESGUACE", pt="FERRO-VELHO", de="SCHROTTPLATZ", fr="CASSE", tr="HURDALIK", pl="ZŁOMOWISKO", zh="废铁场", ja="スクラップ置き場", ko="고철장")
add("Send foot soldiers into a building, up to 10 a roof. Up there they reach 30% further and shoot over rooftops. If the horde beats the door in, they are thrown out.",
    "Send foot soldiers into a building, up to 10 a roof. Up there they reach 30% further, shoot over rooftops and are hard to hit. If the machines beat the door in, they are thrown out.",
    ru="Отправьте пехоту в здание, до 10 на крышу. Там они бьют на 30% дальше, стреляют поверх крыш, и в них трудно попасть. Если машины выбьют дверь, их выбросит на улицу.",
    es="Envía soldados a pie a un edificio, hasta 10 por azotea. Allí alcanzan un 30% más lejos, disparan por encima de los tejados y son difíciles de alcanzar. Si las máquinas derriban la puerta, salen expulsados.",
    pt="Mande soldados a pé para um prédio, até 10 por telhado. Lá em cima alcançam 30% mais longe, atiram por cima dos telhados e são difíceis de acertar. Se as máquinas arrombarem a porta, eles são jogados para fora.",
    de="Schick Fußsoldaten in ein Gebäude, bis zu 10 pro Dach. Oben reichen sie 30% weiter, schießen über Dächer und sind schwer zu treffen. Brechen die Maschinen die Tür ein, fliegen sie raus.",
    fr="Envoyez des fantassins dans un bâtiment, jusqu'à 10 par toit. Là-haut, ils portent 30 % plus loin, tirent par-dessus les toits et sont difficiles à toucher. Si les machines enfoncent la porte, ils sont jetés dehors.",
    tr="Piyadeleri bir binaya gönderin, çatı başına en fazla 10. Yukarıda %30 daha uzağa erişir, çatıların üzerinden ateş eder ve zor vurulurlar. Makineler kapıyı kırarsa dışarı atılırlar.",
    pl="Wyślij piechotę do budynku, do 10 na dach. Tam sięgają 30% dalej, strzelają ponad dachami i trudno w nich trafić. Jeśli maszyny wyważą drzwi, zostaną wyrzuceni.",
    zh="派步兵进入建筑，每个屋顶最多 10 人。在上面射程远 30%，能越过屋顶射击，而且难以被击中。如果机器撞破大门，他们会被赶出来。",
    ja="歩兵を建物に送り込む（屋上に最大10人）。上では射程が30%伸び、屋根越しに撃て、被弾しにくい。マシンが扉を破ると外に放り出される。",
    ko="보병을 건물에 보냅니다(지붕당 최대 10명). 위에서는 사거리가 30% 늘고, 지붕 너머로 쏘며, 맞히기 어렵습니다. 기계가 문을 부수면 밖으로 내던져집니다.")
add("Sandbags cost 16 a piece: drag to draw a line. Your troops fire over them while the horde chews through. An MG nest (220) behind the wall fires by itself.",
    "Sandbags cost 16 a piece: drag to draw a line. Your troops fire over them while the machines tear through, and the bags stop lasers. An MG nest (220) behind the wall fires by itself.",
    ru="Мешок с песком стоит 16: протяните, чтобы провести линию. Бойцы стреляют поверх, пока машины проламывают их, а мешки останавливают лазеры. Пулемётное гнездо (220) за стеной стреляет само.",
    es="Cada saco terrero cuesta 16: arrastra para trazar una línea. Tus tropas disparan por encima mientras las máquinas los derriban, y los sacos frenan los láseres. Un nido de ametralladora (220) tras el muro dispara solo.",
    pt="Cada saco de areia custa 16: arraste para traçar uma linha. Suas tropas atiram por cima enquanto as máquinas os derrubam, e os sacos param lasers. Um ninho de metralhadora (220) atrás do muro atira sozinho.",
    de="Sandsäcke kosten 16 das Stück: ziehen, um eine Linie zu legen. Deine Truppen feuern darüber, während die Maschinen sich durchreißen, und die Säcke halten Laser auf. Ein MG-Nest (220) hinter der Mauer feuert selbstständig.",
    fr="Les sacs de sable coûtent 16 pièce : faites glisser pour tracer une ligne. Vos troupes tirent par-dessus pendant que les machines les percent, et les sacs arrêtent les lasers. Un nid de mitrailleuse (220) derrière le mur tire tout seul.",
    tr="Kum torbası tanesi 16: bir hat çizmek için sürükleyin. Makineler yıkıp geçerken birlikleriniz üzerinden ateş eder; torbalar lazerleri durdurur. Duvarın arkasındaki makineli yuvası (220) kendi kendine ateş eder.",
    pl="Worek z piaskiem kosztuje 16: przeciągnij, by wyznaczyć linię. Twoje oddziały strzelają nad nimi, gdy maszyny je rozrywają, a worki zatrzymują lasery. Gniazdo KM (220) za murem strzela samo.",
    zh="沙袋每个 16：拖动以画出一道线。机器撕扯沙袋时，你的部队隔着它射击，沙袋还能挡住激光。墙后的机枪巢（220）会自动开火。",
    ja="土のうは1つ16：ドラッグで線を引く。マシンが突き破る間、部隊はその上から撃ち、土のうはレーザーを止める。壁の後ろの機関銃座（220）は自動で撃つ。",
    ko="모래주머니는 개당 16입니다: 드래그해 선을 그리세요. 기계가 뚫는 동안 아군은 그 너머로 쏘고, 모래주머니는 레이저를 막습니다. 벽 뒤의 기관총 진지(220)는 알아서 사격합니다.")
add("Lose no men in a wave: +150 x the wave and half a multiplier step. Walls bitten but none lost: a full step.",
    "Lose no men in a wave: +150 x the wave and half a multiplier step. Walls hit but none lost: a full step.",
    ru="Не потеряйте ни одного бойца за волну: +150 × номер волны и полшага множителя. Стены задеты, но ни одна не потеряна: полный шаг.",
    es="No pierdas ningún hombre en una oleada: +150 x la oleada y medio paso de multiplicador. Muros golpeados pero ninguno perdido: un paso entero.",
    pt="Não perca nenhum homem numa onda: +150 x a onda e meio passo de multiplicador. Muros atingidos mas nenhum perdido: um passo inteiro.",
    de="Verliere in einer Welle keinen Mann: +150 x Welle und ein halber Multiplikatorschritt. Mauern getroffen, aber keine verloren: ein ganzer Schritt.",
    fr="Ne perdez aucun homme pendant une vague : +150 x la vague et un demi-palier de multiplicateur. Murs touchés mais aucun perdu : un palier entier.",
    tr="Bir dalgada hiç asker kaybetmeyin: dalga x 150 ve yarım çarpan adımı. Duvarlar vuruldu ama hiçbiri kaybedilmedi: tam bir adım.",
    pl="Nie strać ani jednego człowieka w fali: +150 x numer fali i pół stopnia mnożnika. Mury trafione, ale żaden nie stracony: pełny stopień.",
    zh="一波内不损失一人：+150 × 波数，并获得半级倍率。墙被击中但没有损失：整整一级。",
    ja="ウェーブで一人も失わない：+150 × ウェーブ数と倍率半段階。壁は被弾したが失わなかった：1段階。",
    ko="웨이브에서 한 명도 잃지 않으면: +150 × 웨이브, 배율 반 단계. 벽이 맞았지만 하나도 잃지 않으면: 한 단계.")
add("On a roof troops reach 30% further, see over rooftops and take only 40% of a spitter's stone.",
    "On a roof troops reach 30% further, see over rooftops and are hit by lasers less than half as often.",
    ru="На крыше бойцы бьют на 30% дальше, видят поверх крыш, а лазеры попадают в них вдвое реже.",
    es="En una azotea las tropas alcanzan un 30% más lejos, ven por encima de los tejados y los láseres les aciertan menos de la mitad de veces.",
    pt="Num telhado as tropas alcançam 30% mais longe, enxergam por cima dos telhados e são atingidas por lasers menos da metade das vezes.",
    de="Auf einem Dach reichen Truppen 30% weiter, sehen über Dächer und werden von Lasern weniger als halb so oft getroffen.",
    fr="Sur un toit, les troupes portent 30 % plus loin, voient par-dessus les toits et sont touchées par les lasers moins de deux fois moins souvent.",
    tr="Çatıdaki birlikler %30 daha uzağa erişir, çatıların üzerini görür ve lazerler onları yarıdan az sıklıkla vurur.",
    pl="Na dachu oddziały sięgają 30% dalej, widzą ponad dachami, a lasery trafiają je o ponad połowę rzadziej.",
    zh="屋顶上的部队射程远 30%，能看到屋顶另一侧，被激光命中的几率不到一半。",
    ja="屋上の部隊は射程が30%伸び、屋根越しに見え、レーザーの命中は半分以下になる。",
    ko="지붕 위 병력은 사거리가 30% 늘고, 지붕 너머를 보며, 레이저에 맞는 빈도가 절반 이하로 줄어듭니다.")
add("Brutes come from wave 4 and break a sandbag in 4 blows. Kill one before it touches anything for +75 score.",
    "Whale mechs come from wave 4 and break a sandbag in 4 blows. Kill one before it touches anything for +75 score.",
    ru="Мехи Whale появляются с 4-й волны и ломают мешок с песком за 4 удара. Убейте одного, пока он ничего не коснулся: +75 очков.",
    es="Los mechs Whale llegan desde la oleada 4 y rompen un saco terrero en 4 golpes. Derriba uno antes de que toque nada: +75 puntos.",
    pt="Os mechs Whale chegam a partir da onda 4 e quebram um saco de areia em 4 golpes. Abata um antes que toque em algo: +75 pontos.",
    de="Whale-Mechs kommen ab Welle 4 und brechen einen Sandsack mit 4 Schlägen. Erledige einen, bevor er etwas berührt: +75 Punkte.",
    fr="Les méchas Whale arrivent dès la vague 4 et brisent un sac de sable en 4 coups. Abattez-en un avant qu'il ne touche quoi que ce soit : +75 points.",
    tr="Whale robotları 4. dalgadan itibaren gelir ve bir kum torbasını 4 darbede yıkar. Bir şeye dokunmadan birini öldürün: +75 puan.",
    pl="Mechy Whale pojawiają się od 4. fali i łamią worek z piaskiem w 4 ciosach. Zniszcz jednego, zanim czegoś dotknie: +75 punktów.",
    zh="Whale 机甲从第 4 波开始出现，4 下就能砸破一个沙袋。在它碰到任何东西前击毁它：+75 分。",
    ja="Whale メカはウェーブ4から現れ、4撃で土のうを壊す。何かに触れる前に倒せば +75 点。",
    ko="Whale 메크는 4웨이브부터 나오며 모래주머니를 4번에 부숩니다. 무엇이든 건드리기 전에 처치하면 +75점.")
add("The red BREAKERS pin marks the nearest brute in a wave. Snipers and grenadiers there save your wall.",
    "The red BREAKERS pin marks the nearest Whale mech in a wave. Snipers and grenadiers there save your wall.",
    ru="Красная метка BREAKERS показывает ближайший мех Whale в волне. Снайперы и гранатомётчики там спасут вашу стену.",
    es="El marcador rojo BREAKERS señala el mech Whale más cercano de la oleada. Francotiradores y granaderos allí salvan tu muro.",
    pt="O marcador vermelho BREAKERS mostra o mech Whale mais próximo da onda. Atiradores e granadeiros ali salvam seu muro.",
    de="Die rote BREAKERS-Markierung zeigt den nächsten Whale-Mech einer Welle. Scharfschützen und Grenadiere dort retten deine Mauer.",
    fr="Le repère rouge BREAKERS indique le mécha Whale le plus proche de la vague. Des tireurs d'élite et des grenadiers à cet endroit sauvent votre mur.",
    tr="Kırmızı BREAKERS işareti dalgadaki en yakın Whale robotunu gösterir. Oradaki keskin nişancılar ve bombacılar duvarınızı kurtarır.",
    pl="Czerwona pinezka BREAKERS wskazuje najbliższego mecha Whale w fali. Snajperzy i granatnicy w tym miejscu ocalą twój mur.",
    zh="红色 BREAKERS 标记指出本波最近的 Whale 机甲。在那里布置狙击手和掷弹兵能保住你的墙。",
    ja="赤い BREAKERS ピンはウェーブ内で最も近い Whale メカを示す。そこに狙撃兵と擲弾兵を置けば壁を守れる。",
    ko="빨간 BREAKERS 핀은 웨이브에서 가장 가까운 Whale 메크를 표시합니다. 그곳에 저격수와 척탄병을 두면 벽을 지킵니다.")
add("Armoured infected take only 35% from most guns. Sniper and Gun Truck rounds go straight through armour.",
    "Ironclads take only 35% from most guns. Sniper and Gun Truck rounds go straight through armour.",
    ru="Ironclad получают лишь 35% от большинства оружия. Пули снайпера и боевого пикапа пробивают броню насквозь.",
    es="Los Ironclad reciben solo el 35% de la mayoría de armas. Las balas de francotirador y del camión artillado atraviesan el blindaje.",
    pt="Os Ironclads recebem só 35% da maioria das armas. Balas de atirador e da caminhonete armada atravessam a blindagem.",
    de="Ironclads nehmen von den meisten Waffen nur 35%. Geschosse von Scharfschützen und Waffenwagen gehen glatt durch Panzerung.",
    fr="Les Ironclads ne subissent que 35 % de la plupart des armes. Les balles du tireur d'élite et du camion armé traversent le blindage.",
    tr="Ironclad'lar çoğu silahtan yalnızca %35 hasar alır. Keskin nişancı ve silahlı kamyon mermileri zırhı doğrudan deler.",
    pl="Ironclad obrywają tylko 35% od większości broni. Pociski snajpera i uzbrojonej ciężarówki przebijają pancerz na wylot.",
    zh="Ironclad 对多数枪械只承受 35% 伤害。狙击手和武装卡车的子弹能直接穿甲。",
    ja="Ironclad は大半の銃から35%しかダメージを受けない。狙撃兵とガントラックの弾は装甲を貫通する。",
    ko="Ironclad는 대부분의 총기에서 35%만 피해를 받습니다. 저격수와 무장 트럭의 탄은 장갑을 그대로 관통합니다.")
add("About 1 in 3 buildings past 60 m hide 5 to 14 infected, who burst out when a man gets near the door.",
    "About 1 in 3 buildings past 60 m hide 5 to 14 dormant machines, which burst out when a man gets near the door.",
    ru="Примерно каждое третье здание дальше 60 м скрывает от 5 до 14 спящих машин, которые вырываются, когда боец подходит к двери.",
    es="Cerca de 1 de cada 3 edificios a más de 60 m esconde de 5 a 14 máquinas latentes, que salen en tromba cuando un hombre se acerca a la puerta.",
    pt="Cerca de 1 em cada 3 prédios além de 60 m esconde de 5 a 14 máquinas adormecidas, que irrompem quando um homem chega perto da porta.",
    de="Etwa jedes dritte Gebäude jenseits von 60 m versteckt 5 bis 14 ruhende Maschinen, die herausbrechen, wenn ein Mann der Tür nahe kommt.",
    fr="Environ 1 bâtiment sur 3 au-delà de 60 m cache 5 à 14 machines en veille, qui jaillissent quand un homme approche de la porte.",
    tr="60 m ötesindeki binaların yaklaşık üçte biri 5 ila 14 uyuyan makine saklar; bir asker kapıya yaklaşınca dışarı fırlarlar.",
    pl="Mniej więcej co trzeci budynek dalej niż 60 m kryje od 5 do 14 uśpionych maszyn, które wyrywają się, gdy ktoś podejdzie do drzwi.",
    zh="60 米外约三分之一的建筑藏着 5 到 14 台休眠机器，有人靠近门口时它们会冲出来。",
    ja="60 m より先の建物の約3つに1つに休眠中のマシンが5〜14体潜み、兵士が扉に近づくと飛び出してくる。",
    ko="60 m 너머 건물 약 3채 중 1채에 휴면 중인 기계 5~14대가 숨어 있으며, 병사가 문에 다가가면 뛰쳐나옵니다.")
add("Sleepers in the streets pay only 1 supply per 5 kills and score nothing. Waking them is rarely worth it.",
    "Dormant machines in the streets pay only 1 supply per 5 kills and score nothing. Waking them is rarely worth it.",
    ru="Спящие машины на улицах дают лишь 1 снабжение за 5 убийств и не дают очков. Будить их редко стоит.",
    es="Las máquinas latentes de las calles dan solo 1 de suministros por cada 5 bajas y no puntúan. Despertarlas rara vez compensa.",
    pt="Máquinas adormecidas nas ruas dão só 1 de suprimentos a cada 5 abates e não pontuam. Acordá-las raramente compensa.",
    de="Ruhende Maschinen in den Straßen bringen nur 1 Nachschub pro 5 Abschüsse und keine Punkte. Sie zu wecken lohnt sich selten.",
    fr="Les machines en veille dans les rues ne rapportent que 1 ravitaillement pour 5 éliminations et aucun point. Les réveiller vaut rarement la peine.",
    tr="Sokaklardaki uyuyan makineler 5 leş başına yalnızca 1 ikmal verir ve puan getirmez. Onları uyandırmak nadiren değer.",
    pl="Uśpione maszyny na ulicach dają tylko 1 zaopatrzenia za 5 zabitych i żadnych punktów. Budzenie ich rzadko się opłaca.",
    zh="街上的休眠机器每 5 次击杀只给 1 补给，且不计分。叫醒它们很少划算。",
    ja="街の休眠マシンは5体撃破で補給1しか出ず、スコアにもならない。起こす価値はめったにない。",
    ko="거리의 휴면 기계는 5대 처치당 보급 1만 주고 점수는 없습니다. 깨울 가치는 거의 없습니다.")
add("Puts back every wall and gun the horde knocked down, where it stood, and repairs every damaged one, for the price shown.",
    "Puts back every wall and gun the machines knocked down, where it stood, and repairs every damaged one, for the price shown.",
    ru="Восстанавливает на прежних местах все стены и орудия, которые снесли машины, и чинит все повреждённые — за указанную цену.",
    es="Repone cada muro y arma que derribaron las máquinas, donde estaban, y repara los dañados, por el precio indicado.",
    pt="Recoloca cada muro e arma que as máquinas derrubaram, onde estavam, e conserta os danificados, pelo preço mostrado.",
    de="Stellt jede Mauer und jedes Geschütz, das die Maschinen umgeworfen haben, an seinem Platz wieder auf und repariert alle beschädigten, zum angezeigten Preis.",
    fr="Remet en place chaque mur et arme abattus par les machines, là où ils étaient, et répare tous ceux qui sont endommagés, au prix indiqué.",
    tr="Makinelerin yıktığı her duvarı ve silahı yerine koyar, hasarlı olanları onarır; gösterilen fiyata.",
    pl="Odstawia na miejsce każdy mur i działo zburzone przez maszyny i naprawia wszystkie uszkodzone, za podaną cenę.",
    zh="把被机器推倒的每道墙和每门炮放回原位，并修好所有受损的，价格如图所示。",
    ja="マシンに倒された壁と銃をすべて元の場所に戻し、損傷したものを修理する。表示の価格で。",
    ko="기계가 무너뜨린 벽과 포를 모두 원래 자리에 되돌리고 손상된 것을 수리합니다. 표시된 가격입니다.")
add("Hold the cordon. They do not stop coming.", "GRIDMIND's machines do not stop coming. Hold the cordon.",
    ru="Машины GRIDMIND не прекращают наступать. Держите оцепление.", es="Las máquinas de GRIDMIND no dejan de venir. Mantén el cordón.",
    pt="As máquinas da GRIDMIND não param de vir. Segure o cordão.", de="GRIDMINDs Maschinen hören nicht auf zu kommen. Halte den Sperrgürtel.",
    fr="Les machines de GRIDMIND ne cessent d'arriver. Tenez le cordon.", tr="GRIDMIND'un makineleri gelmeye devam ediyor. Kordonu tutun.",
    pl="Maszyny GRIDMIND nie przestają nadciągać. Utrzymaj kordon.", zh="GRIDMIND 的机器源源不断。守住封锁线。",
    ja="GRIDMIND のマシンは止まらない。封鎖線を守れ。", ko="GRIDMIND의 기계는 멈추지 않습니다. 봉쇄선을 지키세요.")
add("Fly it anywhere like a truck: select, right-click. Two miniguns. Nothing on foot can touch it, except throwers.",
    "Fly it anywhere like a truck: select, right-click. Two miniguns. Nothing on foot can touch it, except Mooners.",
    ru="Летает куда угодно, как пикап: выделить, правый клик. Два миниган. Ничто на земле его не достанет, кроме Mooner.",
    es="Vuela a cualquier parte como un camión: selecciona y clic derecho. Dos miniguns. Nada a pie puede tocarlo, salvo los Mooners.",
    pt="Voe para qualquer lugar como uma caminhonete: selecione, clique direito. Duas miniguns. Nada a pé o alcança, exceto Mooners.",
    de="Flieg ihn überallhin wie einen Wagen: auswählen, Rechtsklick. Zwei Miniguns. Nichts zu Fuß kann ihm etwas, außer Moonern.",
    fr="Pilotez-le partout comme un camion : sélection, clic droit. Deux miniguns. Rien à pied ne peut l'atteindre, sauf les Mooners.",
    tr="Kamyon gibi her yere uçurun: seçin, sağ tıklayın. İki minigun. Yerdeki hiçbir şey ona dokunamaz, Mooner'lar hariç.",
    pl="Lataj nim wszędzie jak ciężarówką: zaznacz, prawy klik. Dwa miniguny. Nic na ziemi go nie dosięgnie, poza Moonerami.",
    zh="像卡车一样随处飞：选中，右键。两挺转管机枪。地面上什么都碰不到它，除了 Mooner。",
    ja="トラックのようにどこへでも飛べる：選択して右クリック。ミニガン2門。地上の敵は Mooner 以外手出しできない。",
    ko="트럭처럼 어디로든 날아갑니다: 선택 후 우클릭. 미니건 두 정. 지상의 무엇도 닿지 못합니다. Mooner만 빼고.")
add("Blood Money", "Scrap Money", ru="Деньги за лом", es="Dinero de chatarra", pt="Dinheiro de sucata", de="Schrottgeld", fr="Argent de la ferraille",
    tr="Hurda Parası", pl="Pieniądze ze złomu", zh="废铁钱", ja="スクラップマネー", ko="고철 값")
add("INFECTED, EST.", "MACHINES, EST.", ru="МАШИНЫ (ОЦЕНКА)", es="MÁQUINAS, EST.", pt="MÁQUINAS, EST.", de="MASCHINEN, GESCH.", fr="MACHINES, EST.",
    tr="MAKİNELER, TAHMİNİ", pl="MASZYNY, SZAC.", zh="机器（估计）", ja="マシン（推定）", ko="기계(추정)")
add("QUARANTINE ZONE", "CORDON ZONE", ru="ЗОНА ОЦЕПЛЕНИЯ", es="ZONA DEL CORDÓN", pt="ZONA DO CORDÃO", de="SPERRZONE", fr="ZONE DU CORDON", tr="KORDON BÖLGESİ", pl="STREFA KORDONU", zh="封锁线区域", ja="封鎖線区域", ko="봉쇄선 구역")
add("EVACUATION FLIGHTS SUSPENDED", "GRIDMIND DRONES OVER THE RIVER", ru="ДРОНЫ GRIDMIND НАД РЕКОЙ", es="DRONES DE GRIDMIND SOBRE EL RÍO",
    pt="DRONES DA GRIDMIND SOBRE O RIO", de="GRIDMIND-DROHNEN ÜBER DEM FLUSS", fr="DRONES DE GRIDMIND AU-DESSUS DU FLEUVE", tr="NEHRİN ÜZERİNDE GRIDMIND DRONLARI",
    pl="DRONY GRIDMIND NAD RZEKĄ", zh="GRIDMIND 无人机在河上空", ja="川の上空に GRIDMIND のドローン", ko="강 위에 GRIDMIND 드론")
# New strings.
add(None, "Zappers stop at 18 m and fire lasers. Men behind sandbags or on a roof are hit far less, and men inside a building cannot be hit.",
    ru="Zapper останавливаются в 18 м и стреляют лазерами. В бойцов за мешками с песком или на крыше попадают гораздо реже, а в тех, кто в здании, — никогда.",
    es="Los Zapper se detienen a 18 m y disparan láseres. A los hombres tras sacos terreros o en una azotea les aciertan mucho menos, y a los que están dentro de un edificio, nunca.",
    pt="Os Zappers param a 18 m e disparam lasers. Homens atrás de sacos de areia ou num telhado são atingidos bem menos, e quem está dentro de um prédio não pode ser atingido.",
    de="Zappers bleiben auf 18 m stehen und feuern Laser. Männer hinter Sandsäcken oder auf einem Dach werden viel seltener getroffen, Männer in einem Gebäude gar nicht.",
    fr="Les Zappers s'arrêtent à 18 m et tirent au laser. Les hommes derrière des sacs de sable ou sur un toit sont bien moins touchés, et ceux à l'intérieur d'un bâtiment ne peuvent pas l'être.",
    tr="Zapper'lar 18 m'de durup lazer atar. Kum torbası arkasındaki ya da çatıdaki askerler çok daha az vurulur; bina içindekiler hiç vurulamaz.",
    pl="Zapper zatrzymują się 18 m dalej i strzelają laserami. Ludzi za workami z piaskiem lub na dachu trafiają znacznie rzadziej, a tych w budynku wcale.",
    zh="Zapper 会停在 18 米外发射激光。沙袋后或屋顶上的士兵被命中的次数少得多，建筑内的士兵则不会被击中。",
    ja="Zapper は 18 m で止まりレーザーを撃つ。土のうの後ろや屋上の兵士はずっと当たりにくく、建物内の兵士には当たらない。",
    ko="Zapper는 18 m에서 멈춰 레이저를 쏩니다. 모래주머니 뒤나 지붕 위의 병사는 훨씬 덜 맞고, 건물 안의 병사는 맞지 않습니다.")
add(None, "Lasers: a wall takes most bolts aimed at men behind it, roofs cut the hits by more than half, and men inside a building cannot be shot.",
    ru="Лазеры: стена принимает большинство выстрелов по бойцам за ней, крыши сокращают попадания больше чем вдвое, а в бойцов внутри здания стрелять нельзя.",
    es="Láseres: un muro recibe la mayoría de los disparos dirigidos a los hombres tras él, las azoteas reducen los impactos a menos de la mitad y a los hombres dentro de un edificio no se les puede disparar.",
    pt="Lasers: um muro absorve a maioria dos disparos contra os homens atrás dele, telhados cortam os acertos em mais da metade, e homens dentro de um prédio não podem ser alvejados.",
    de="Laser: Eine Mauer fängt die meisten Schüsse auf Männer dahinter ab, Dächer senken die Treffer um mehr als die Hälfte, und Männer in einem Gebäude können nicht beschossen werden.",
    fr="Lasers : un mur encaisse la plupart des tirs visant les hommes derrière lui, les toits réduisent les impacts de plus de moitié, et les hommes à l'intérieur d'un bâtiment ne peuvent pas être visés.",
    tr="Lazerler: duvar, arkasındaki askerlere atılan atışların çoğunu üstlenir; çatılar isabetleri yarıdan fazla azaltır; bina içindeki askerler vurulamaz.",
    pl="Lasery: mur przyjmuje większość strzałów w ludzi za nim, dachy zmniejszają trafienia o ponad połowę, a do ludzi w budynku nie da się strzelać.",
    zh="激光：墙会挡下大部分射向其后士兵的光束，屋顶让命中减少一半以上，建筑内的士兵无法被射击。",
    ja="レーザー：壁は背後の兵士を狙った射撃の大半を受け止め、屋上は命中を半分以下にし、建物内の兵士は撃たれない。",
    ko="레이저: 벽은 그 뒤 병사를 노린 사격 대부분을 막고, 지붕은 명중을 절반 이하로 줄이며, 건물 안 병사는 맞지 않습니다.")


def main():
    scripts = os.path.join(ROOT, 'Assets', 'Scripts')
    srcs = {f: open(os.path.join(scripts, f), encoding='utf-8').read() for f in os.listdir(scripts) if f.endswith('.cs')}
    changed = set()
    for old, new, _ in E:
        if old is None:
            continue
        lit = lambda t: '"' + '", "'.join(p.replace('\\', '\\\\').replace('"', '\\"') for p in t.split('|')) + '"'
        q = lit(old)
        hits = 0
        for f, s in srcs.items():
            n = s.count(q)
            if n:
                srcs[f] = s.replace(q, lit(new))
                hits += n
                changed.add(f)
        print('%2d  %s' % (hits, old[:70]))
    for f in changed:
        with open(os.path.join(scripts, f), 'w', encoding='utf-8', newline='') as fh:
            fh.write(srcs[f])
    for code in CODES:
        p = os.path.join(ROOT, 'Assets', 'Resources', 'Lang', code + '.json')
        table = json.load(open(p, encoding='utf-8'))
        swap = {old: (new, tr[code]) for old, new, tr in E if old is not None}
        out = {}
        for k, v in table.items():
            if k in swap:
                k, v = swap[k]
            out[k] = v
        for old, new, tr in E:
            out.setdefault(new, tr[code])
        with open(p, 'w', encoding='utf-8', newline='\n') as fh:
            json.dump(out, fh, ensure_ascii=False, indent=1)
    print('tables:', ', '.join(CODES))


if __name__ == '__main__':
    sys.exit(main())
