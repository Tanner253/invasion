# INVASION glossary

The words the game uses for its own things, fixed per language so every screen says the same. Translators keep to
these; a new term goes here first. Tone: terse, military radio, no jokes added, no exclamation marks the English does
not have. Titles and buttons that are upper case in English are upper case in the translation (Turkish i -> İ,
German ß -> SS, written out in the table, not left to code).

The game's name, INVASION, is never translated or transliterated: the same Latin capitals in every language. Nor are
the machine AI (GRIDMIND) and the robots' names (Drone, Zapper, Ironclad, Mooner, Whale, Rugger, Uplink):
proper names in Latin letters, with the language's own word for mech or robot beside them where the sentence needs it.

How the tables work, how to add a string or a language: the header comments of Assets/Scripts/L.cs,
Tools/lang/extract.py and Tools/lang/subset.py.

| English | ru | es | pt-BR | de | fr | tr | pl | zh-Hans | ja | ko |
|---|---|---|---|---|---|---|---|---|---|---|
| supply (the currency) | снабжение | suministros | suprimentos | Nachschub | ravitaillement | ikmal | zaopatrzenie | 补给 | 補給 | 보급 |
| Command Post (POST) | командный пункт (КП) | puesto de mando (PUESTO) | posto de comando (POSTO) | Gefechtsstand (STAND) | poste de commandement (PC) | komuta merkezi (KM) | stanowisko dowodzenia (SD) | 指挥所 | 指揮所 | 지휘소 |
| wave | волна | oleada | onda | Welle | vague | dalga | fala | 波 (第{0}波) | ウェーブ | 웨이브 |
| cordon | оцепление | cordón | cordão | Sperrgürtel | cordon | kordon | kordon | 封锁线 | 封鎖線 | 봉쇄선 |
| horde | орда | horda | horda | Horde | horde | sürü | horda | 尸潮 | 大群 | 무리 |
| machines (the enemy) | машины | máquinas | máquinas | Maschinen | machines | makineler | maszyny | 机器 | マシン | 기계 |
| mech (Whale mech) | мех | mech | mech | Mech | mécha | robot | mech | 机甲 | メカ | 메크 |
| laser, bolt | лазер, выстрел | láser, disparo | laser, disparo | Laser, Schuss | laser, tir | lazer, atış | laser, strzał | 激光 | レーザー | 레이저 |
| hostiles | противник | hostiles | hostis | Feinde | hostiles | düşman | wrogowie | 敌人 | 敵 | 적 |
| upgrade (draft card) | улучшение | mejora | melhoria | Upgrade | amélioration | geliştirme | ulepszenie | 强化 | 強化 | 강화 |
| card | карта | carta | carta | Karte | carte | kart | karta | 卡牌 | カード | 카드 |
| draft (choosing an upgrade) | выбор улучшения | elección de mejora | escolha de melhoria | Upgrade-Wahl | choix d'amélioration | geliştirme seçimi | wybór ulepszenia | 选择强化 | 強化選択 | 강화 선택 |
| reroll (NEW CARDS) | новые карты | cartas nuevas | novas cartas | neue Karten | nouvelles cartes | yeni kartlar | nowe karty | 换一批 | 引き直し | 새 카드 |
| ranked | рейтинг (рейтинговый) | clasificatoria | ranqueada | Ranked | classé | dereceli | rankingowa | 排位 | ランク戦 | 랭크전 |
| leaderboard | таблица лидеров | clasificación | classificação | Bestenliste | classement | liderlik tablosu | ranking | 排行榜 | ランキング | 순위표 |
| co-op | кооператив | cooperativo | cooperativo | Koop | coop | ortak oyun | kooperacja | 合作 | 協力 | 협동 |
| commendations (kept between runs) | награды | condecoraciones | condecorações | Auszeichnungen | citations | nişan | odznaczenia | 嘉奖 | 勲章 | 훈장 |
| run (one game until the post falls) | забег | partida | partida | Einsatz | partie | tur | rozgrywka | 本局 | ラン | 판 |
| force (troop limit) | численность | efectivos | efetivo | Truppenstärke (STÄRKE) | effectif | kuvvet | stan osobowy (STAN) | 兵力 | 兵力 | 병력 |
| score / kills | счёт / убийства | puntos / bajas | pontos / abates | Punkte / Abschüsse | score / éliminations | puan / leş | punkty / zabici | 得分 / 击杀 | スコア / 撃破 | 점수 / 처치 |
| Depot | склад | depósito | depósito | Depot | dépôt | depo | skład | 仓库 | 補給所 | 보급고 |
| Barracks | казарма | cuartel | quartel | Kaserne | caserne | kışla | koszary | 兵营 | 兵舎 | 병영 |
| Armory | арсенал | arsenal | arsenal | Waffenkammer | armurerie | cephanelik | zbrojownia | 军械库 | 武器庫 | 무기고 |
| Comms Tower | вышка связи | torre de radio | torre de rádio | Funkturm | tour radio | telsiz kulesi | wieża łączności | 通讯塔 | 通信塔 | 통신탑 |
| Motor Pool | автопарк | parque móvil | garagem | Fuhrpark | parc auto | araç parkı | park maszyn | 车辆场 | 車両基地 | 차량기지 |
| Helipad | вертодром | helipuerto | heliponto | Hubschrauberplatz | héliport | helipad | lądowisko | 直升机坪 | ヘリパッド | 헬기장 |
| Tech Annex | техкорпус | anexo técnico | anexo técnico | Technikanbau | annexe technique | teknik bina | aneks techniczny | 技术附楼 | 技術棟 | 기술 별관 |
| Double Bay | двойной отсек | doble nave | baia dupla | Doppelhalle | double baie | çift bölme | podwójny boks | 双训练位 | ダブルベイ | 이중 훈련장 |
| Forward base | передовая база | base avanzada | base avançada | Vorposten | base avancée | ileri üs | wysunięta baza | 前沿基地 | 前線基地 | 전진 기지 |
| Airstrike | авиаудар | ataque aéreo | ataque aéreo | Luftschlag | frappe aérienne | hava saldırısı | nalot | 空袭 | 空爆 | 공습 |
| Gunship (helicopter) | ганшип | artillado | helicóptero de ataque | Kampfhubschrauber | hélico d'assaut | taarruz helikopteri | śmigłowiec bojowy | 武装直升机 | ガンシップ | 건쉽 |
| AC-130 | AC-130 | AC-130 | AC-130 | AC-130 | AC-130 | AC-130 | AC-130 | AC-130 | AC-130 | AC-130 |
| Sandbags | мешки с песком | sacos terreros | sacos de areia | Sandsäcke | sacs de sable | kum torbası | worki z piaskiem | 沙袋 | 土のう | 모래주머니 |
| Barrier (concrete) | бетонный блок | barrera | barreira | Betonsperre | barrière | beton bariyer | zapora | 水泥路障 | コンクリート障壁 | 콘크리트 방벽 |
| Razor wire | колючая проволока | concertina | concertina | Stacheldraht | barbelés | jiletli tel | drut kolczasty | 铁丝网 | 鉄条網 | 철조망 |
| Fuel barrel | бочка с топливом | bidón de combustible | barril de combustível | Treibstofffass | baril de carburant | yakıt varili | beczka z paliwem | 油桶 | ドラム缶 | 연료통 |
| MG nest | пулемётное гнездо | nido de ametralladora | ninho de metralhadora | MG-Nest | nid de mitrailleuse | makineli yuvası | gniazdo KM | 机枪巢 | 機関銃座 | 기관총 진지 |
| Mortar pit | миномётная позиция | foso de mortero | posição de morteiro | Mörserstellung | fosse à mortier | havan mevzisi | stanowisko moździerza | 迫击炮阵地 | 迫撃砲陣地 | 박격포 진지 |
| Rifleman / Rifle Squad | стрелок / стрелковое отделение | fusilero / escuadra de fusileros | fuzileiro / esquadrão de fuzileiros | Schütze / Schützentrupp | fusilier / groupe de fusiliers | tüfekçi / tüfek timi | strzelec / drużyna strzelców | 步枪兵 / 步枪班 | 小銃兵 / 小銃分隊 | 소총병 / 소총 분대 |
| Assault (team) | штурмовик (штурмовая группа) | asalto (equipo de asalto) | assalto (equipe de assalto) | Sturm (Sturmtrupp) | assaut (équipe d'assaut) | taarruz (taarruz timi) | szturmowiec (grupa szturmowa) | 突击兵 (突击组) | 突撃兵 (突撃班) | 돌격병 (돌격조) |
| Breacher | штурмовик-дробовик | brechero | arrombador | Brecher | brécheur | kırıcı | wyważacz | 破门兵 | ブリーチャー | 돌파병 |
| (Machine) Gunner | пулемётчик | ametrallador | metralhador | MG-Schütze | mitrailleur | makineli tüfekçi | erkaemista | 机枪手 | 機関銃手 | 기관총 사수 |
| Sniper | снайпер | francotirador | atirador | Scharfschütze | tireur d'élite | keskin nişancı | snajper | 狙击手 | 狙撃兵 | 저격수 |
| Grenadier | гранатомётчик | granadero | granadeiro | Grenadier | grenadier | bombacı | granatnik | 掷弹兵 | 擲弾兵 | 척탄병 |
| Flamer (Flamethrower) | огнемётчик | lanzallamas | lança-chamas | Flammenwerfer | lance-flammes | alevci | miotacz ognia | 喷火兵 | 火炎放射兵 | 화염방사병 |
| Medic | медик | médico | médico | Sanitäter | infirmier | sıhhiyeci | medyk | 医疗兵 | 衛生兵 | 의무병 |
| Gun truck | боевой пикап | camión artillado | caminhonete armada | Waffenwagen | camion armé | silahlı kamyon | uzbrojona ciężarówka | 武装卡车 | ガントラック | 무장 트럭 |
| Helicopter | вертолёт | helicóptero | helicóptero | Hubschrauber | hélicoptère | helikopter | śmigłowiec | 直升机 | ヘリ | 헬기 |
| RECRUIT / BUILD / SUPPORT (tabs) | НАБОР / СТРОЙКА / ПОДДЕРЖКА | RECLUTAR / CONSTRUIR / APOYO | RECRUTAR / CONSTRUIR / APOIO | REKRUTEN / BAUEN / UNTERSTÜTZUNG | RECRUTER / CONSTRUIRE / SOUTIEN | ASKER / İNŞA / DESTEK | WERBUNEK / BUDOWA / WSPARCIE | 招募 / 建造 / 支援 | 徴募 / 建設 / 支援 | 모병 / 건설 / 지원 |
| research / TECH (tree) | исследование / ТЕХНОЛОГИИ | investigación / TECNOLOGÍA | pesquisa / TECNOLOGIA | Forschung / TECHNIK | recherche / TECHNOLOGIES | araştırma / TEKNOLOJİ | badania / TECHNOLOGIE | 研究 / 科技 | 研究 / 技術 | 연구 / 기술 |
| brutes / runners / bloaters / screamers | громилы / бегуны / раздутые / крикуны | brutos / corredores / hinchados / chillones | brutos / corredores / inchados / gritalhões | Kolosse / Läufer / Blähbäuche / Schreier | brutes / coureurs / gonflés / hurleurs | azmanlar / koşucular / şişkinler / çığlıkçılar | osiłki / biegacze / rozdęci / krzykacze | 巨尸 / 疾行尸 / 胀尸 / 尖啸尸 | ブルート / ランナー / ブローター / スクリーマー | 브루트 / 러너 / 블로터 / 스크리머 |
| demolish / repair | снести / ремонт | demoler / reparar | demolir / reparar | abreißen / reparieren | démolir / réparer | yık / onar | zburz / napraw | 拆除 / 修理 | 解体 / 修理 | 철거 / 수리 |
| rally point | точка сбора | punto de reunión | ponto de reunião | Sammelpunkt | point de ralliement | toplanma noktası | punkt zbiórki | 集结点 | 集結地点 | 집결지 |
| squad / troops | отделение / войска | escuadra / tropas | esquadrão / tropas | Trupp / Truppen | groupe / troupes | tim / birlikler | drużyna / oddziały | 小队 / 部队 | 分隊 / 部隊 | 분대 / 병력 |
| fortifications (walls and guns) | укрепления | fortificaciones | fortificações | Befestigungen | fortifications | tahkimat | umocnienia | 工事 | 防御施設 | 방어 시설 |
| survivors | выжившие | supervivientes | sobreviventes | Überlebende | survivants | hayatta kalanlar | ocalali | 幸存者 | 生存者 | 생존자 |
| charges (demolition) | заряды | cargas | cargas | Sprengladungen | charges | patlayıcı | ładunki | 炸药 | 爆薬 | 폭약 |
