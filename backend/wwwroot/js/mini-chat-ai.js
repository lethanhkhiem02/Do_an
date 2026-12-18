(function () {
    'use strict';

    const drawer = document.getElementById('chat-drawer');
    const launcher = document.getElementById('rfChatLauncher');
    if (!drawer || !launcher) return;

    const els = {
        messages: document.getElementById('rfChatMessages'),
        form: document.getElementById('rfChatForm'),
        input: document.getElementById('rfChatInput'),
        sendBtn: document.getElementById('rfChatSendBtn'),
        resetBtn: document.getElementById('rfChatResetBtn'),
        closeBtn: document.getElementById('rfChatCloseBtn'),
        suggestToggle: document.getElementById('rfChatSuggestToggle'),
        suggestPanel: document.getElementById('rfChatSuggestPanel'),
        suggestTabs: document.getElementById('rfChatSuggestTabs'),
        suggestList: document.getElementById('rfChatSuggestList')
    };

    const lang = (drawer.dataset.lang || 'vi').toLowerCase() === 'en' ? 'en' : 'vi';
    const ownerKey = (drawer.dataset.userKey || 'guest').trim() || 'guest';
    const loginUrl = drawer.dataset.loginUrl || '/Identity/Account/Login';
    const detailBase = drawer.dataset.detailBase || '/PhongTro/Details';
    const STORAGE_KEY = 'rf_mini_chat_ai_v2';
    const MAX_HISTORY = 40;

    const TABS = [
        {
            id: 'find',
            labelVi: 'Tìm phòng',
            labelEn: 'Find rooms',
            items: [
                { vi: 'Phòng phù hợp với tôi', en: 'Rooms suited for me' },
                { vi: 'Phòng gần HUTECH dưới 3 triệu', en: 'Room near HUTECH under 3M' },
                { vi: 'Ký túc xá giá rẻ gần trường', en: 'Affordable dorm near school' },
                { vi: 'Phòng riêng có vệ sinh riêng', en: 'Private room with private bathroom' }
            ]
        },
        {
            id: 'priceArea',
            labelVi: 'Giá & Khu vực',
            labelEn: 'Price & Area',
            items: [
                { vi: 'Phòng dưới 4 triệu Bình Thạnh', en: 'Room under 4M in Binh Thanh' },
                { vi: 'Phòng trống gần Thủ Đức', en: 'Available room near Thu Duc' },
                { vi: 'Phòng có ban công giá mềm', en: 'Affordable room with balcony' },
                { vi: 'Phòng studio full nội thất', en: 'Fully furnished studio room' }
            ]
        },
        {
            id: 'faq',
            labelVi: 'Hỏi đáp nhanh',
            labelEn: 'Quick FAQ',
            items: [
                { vi: 'Cách tìm phòng hiệu quả', en: 'How to search effectively' },
                { vi: 'Tôi muốn tìm phòng', en: 'I want to find a room' },
                { vi: 'Cách xem chi tiết phòng', en: 'How to view room details' },
                { vi: 'Đổi ngôn ngữ ở đâu', en: 'Where to change language' }
            ]
        }
    ];

    const STRINGS = {
        vi: {
            greeting: '👋 Xin chào! Mình là Trợ lý tìm phòng AI của RoomFinder. Hãy mô tả khu vực, mức giá hoặc tiện ích bạn cần (VD: Phòng gần HUTECH dưới 3 triệu), hoặc bấm "Gợi ý" để chọn nhanh.',
            greetReply: 'Chào bạn 👋! Bạn hãy nhập khu vực, trường học hoặc mức giá bạn muốn tìm (VD: Phòng dưới 3 triệu Bình Thạnh), hoặc hỏi "Phòng phù hợp với tôi" nhé.',
            searching: 'Đang tìm phòng phù hợp...',
            viewDetail: 'Xem chi tiết',
            retry: 'Thử lại',
            signIn: 'Đăng nhập ngay',
            authRequired: 'Phiên đăng nhập chưa hợp lệ hoặc tính năng này yêu cầu tài khoản. Vui lòng đăng nhập để tiếp tục.',
            networkError: 'Không thể kết nối tới máy chủ. Vui lòng kiểm tra mạng rồi thử lại.',
            serverFallbackError: 'Không thể hoàn tất tìm kiếm AI lúc này, vui lòng thử lại sau.',
            relaxedNotice: 'Không có phòng khớp 100% mọi tiêu chí, dưới đây là các phòng gợi ý gần nhất:',
            emptyNotice: 'Không có phòng khớp 100% nhu cầu của bạn và hiện chưa có phòng gợi ý phù hợp.',
            foundPrefix: 'Tìm thấy',
            roomUnit: 'phòng phù hợp:',
            perMonth: 'đ/tháng',
            fromSchool: 'Cách trường',
            slotOpen: 'Còn slot trống',
            slotHeld: 'Đang giữ chỗ',
            slotFull: 'Hết slot',
            slotHidden: 'Tạm ẩn'
        },
        en: {
            greeting: '👋 Hi! I am the RoomFinder AI Room Assistant. Describe your preferred area, budget, or amenities (e.g., Room near HUTECH under 3M), or tap "Suggest" for quick options.',
            greetReply: 'Hi there 👋! Tell me the area, university, or price range you are looking for, or try "Rooms suited for me".',
            searching: 'Searching for matching rooms...',
            viewDetail: 'View details',
            retry: 'Try again',
            signIn: 'Sign in',
            authRequired: 'Please sign in to use this search feature.',
            networkError: 'Could not connect to the server. Please check your connection and try again.',
            serverFallbackError: 'Could not complete AI search right now, please try again later.',
            relaxedNotice: 'No room matched 100% of your criteria; here are the closest suggested rooms:',
            emptyNotice: 'No room matched 100% of your needs, and no suggested rooms are available right now.',
            foundPrefix: 'Found',
            roomUnit: 'matching room(s):',
            perMonth: 'VND/mo',
            fromSchool: 'From school',
            slotOpen: 'Available',
            slotHeld: 'Reserved',
            slotFull: 'Slot full',
            slotHidden: 'Hidden'
        }
    };

    const t = (key) => (STRINGS[lang] && STRINGS[lang][key]) || STRINGS.vi[key] || key;

    const LABEL_LOOKUP = new Map();
    TABS.forEach((tab) => {
        tab.items.forEach((item) => {
            LABEL_LOOKUP.set(item.vi, item);
        });
    });
    const EXTRA_SUGGESTIONS = [
        { vi: 'Phòng trống mới đăng', en: 'Newly posted available rooms' },
        { vi: 'Phòng gần HUTECH dưới 3.5 triệu', en: 'Room near HUTECH under 3.5M' },
        { vi: 'Phòng gần HUTECH dưới 4 triệu', en: 'Room near HUTECH under 4M' },
        { vi: 'Phòng có ban công gần trường', en: 'Room with balcony near school' },
        { vi: 'Cái nào rẻ nhất?', en: 'Which one is the cheapest?' },
        { vi: 'Phòng đầu điện nước bao nhiêu?', en: 'What are utility rates of the 1st room?' },
        { vi: 'Có phòng nào rẻ hơn không?', en: 'Are there any cheaper rooms?' },
        { vi: 'Phòng đầu cách trường bao nhiêu km?', en: 'How far is the 1st room from school?' },
        { vi: 'Phòng đầu tiền cọc bao nhiêu?', en: 'What is the deposit of the 1st room?' },
        { vi: 'Phòng đầu tiện ích xung quanh có gì?', en: 'What amenities are near the 1st room?' }
    ];
    EXTRA_SUGGESTIONS.forEach((item) => LABEL_LOOKUP.set(item.vi, item));

    const displayPrompt = (viText) => {
        if (lang !== 'en') return viText;
        const found = LABEL_LOOKUP.get(viText);
        if (found) return found.en;
        const underM = /^Phòng dưới (\d+) triệu$/.exec(viText);
        if (underM) return `Room under ${underM[1]}M`;
        return viText;
    };

    const GREETING_WORDS = new Set([
        'alo', 'hi', 'hello', 'hey', 'chào', 'xin chào', 'chào bạn', 'chào trợ lý'
    ]);

    const normalizeText = (raw) => (raw || '')
        .toLowerCase()
        .trim()
        .replace(/[!?.,:;~…]+$/g, '')
        .replace(/\s+/g, ' ')
        .trim();

    // Chỉ xử lý cục bộ nhóm chào hỏi siêu ngắn; câu hỏi tìm kiếm, gợi ý cá nhân ("phù hợp với tôi")
    // và hỏi nối ("cái nào rẻ nhất", "điện nước", "tiền cọc") nhường cho backend xử lý động.
    const classifyLocal = (raw) => {
        const norm = normalizeText(raw);
        if (!norm) return null;
        if (GREETING_WORDS.has(norm)) {
            return { type: 'local', replyKey: 'greetReply' };
        }
        return null;
    };

    const buildFallbackSuggestions = () => [
        'Phòng phù hợp với tôi',
        'Phòng gần HUTECH dưới 3 triệu',
        'Phòng dưới 4 triệu Bình Thạnh',
        'Ký túc xá giá rẻ gần trường'
    ];

    const formatPrice = (gia) => {
        const num = Number(gia);
        if (!Number.isFinite(num) || num <= 0) return '--';
        return Math.round(num).toLocaleString('vi-VN') + ' ' + t('perMonth');
    };

    const statusBadgeInfo = (trangThai) => {
        switch (trangThai) {
            case 'DangGiuCho':
                return { label: t('slotHeld'), cls: 'rf-chat-room-card__status rf-chat-room-card__status--warn' };
            case 'DaChoThue':
                return { label: t('slotFull'), cls: 'rf-chat-room-card__status rf-chat-room-card__status--full' };
            case 'HetHienThi':
                return { label: t('slotHidden'), cls: 'rf-chat-room-card__status rf-chat-room-card__status--full' };
            default:
                return { label: t('slotOpen'), cls: 'rf-chat-room-card__status' };
        }
    };

    const createGreetingMsg = () => ({
        id: 'greet',
        role: 'bot',
        kind: 'greeting',
        intent: 'faq',
        textKey: 'greeting',
        rooms: [],
        suggestions: buildFallbackSuggestions(),
        shouldAnimate: false
    });

    let state = {
        ownerKey: ownerKey,
        messages: [createGreetingMsg()],
        lastRoomIds: [],
        lastTruongKey: null,
        lastKhuVuc: null,
        isSending: false,
        activeTab: TABS[0].id,
        suggestOpen: false,
        requestToken: 0,
        activeAbort: null
    };

    const saveHistory = () => {
        try {
            const serializable = state.messages.slice(-MAX_HISTORY).map((m) => ({
                id: m.id,
                role: m.role,
                kind: m.kind,
                intent: m.intent || 'search',
                text: m.text || '',
                textKey: m.textKey || '',
                queryVi: m.queryVi || '',
                lyDoCaNhanHoa: m.lyDoCaNhanHoa || '',
                relaxed: Boolean(m.relaxed),
                emptyResult: Boolean(m.emptyResult),
                needsAuth: Boolean(m.needsAuth),
                rooms: Array.isArray(m.rooms) ? m.rooms : [],
                suggestions: Array.isArray(m.suggestions) ? m.suggestions : []
            }));
            sessionStorage.setItem(STORAGE_KEY, JSON.stringify({
                ownerKey: state.ownerKey,
                lastRoomIds: state.lastRoomIds,
                lastTruongKey: state.lastTruongKey,
                lastKhuVuc: state.lastKhuVuc,
                messages: serializable
            }));
        } catch (_) {
            // Ignore storage quota/private-mode errors
        }
    };

    const loadHistory = () => {
        try {
            const raw = sessionStorage.getItem(STORAGE_KEY);
            if (!raw) return;
            const parsed = JSON.parse(raw);
            if (!parsed || parsed.ownerKey !== ownerKey || !Array.isArray(parsed.messages) || parsed.messages.length === 0) {
                sessionStorage.removeItem(STORAGE_KEY);
                return;
            }
            state.messages = parsed.messages.map((m) => Object.assign({}, m, { shouldAnimate: false }));
            state.lastRoomIds = Array.isArray(parsed.lastRoomIds) ? parsed.lastRoomIds : [];
            state.lastTruongKey = parsed.lastTruongKey || null;
            state.lastKhuVuc = Array.isArray(parsed.lastKhuVuc) ? parsed.lastKhuVuc : null;
        } catch (_) {
            sessionStorage.removeItem(STORAGE_KEY);
        }
    };

    const updateResetVisibility = () => {
        const hasUser = state.messages.some((m) => m.role === 'user');
        els.resetBtn.classList.toggle('d-none', !hasUser);
    };

    const scrollToBottom = (instant) => {
        requestAnimationFrame(() => {
            els.messages.scrollTo({
                top: els.messages.scrollHeight,
                behavior: instant ? 'auto' : 'smooth'
            });
        });
    };

    const setSuggestOpen = (open) => {
        state.suggestOpen = open;
        els.suggestPanel.classList.toggle('d-none', !open);
        els.suggestPanel.setAttribute('aria-hidden', String(!open));
        els.suggestToggle.setAttribute('aria-expanded', String(open));
    };

    const renderSuggestPanel = () => {
        els.suggestTabs.replaceChildren();
        TABS.forEach((tab) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'rf-chat-suggest-tab' + (tab.id === state.activeTab ? ' is-active' : '');
            btn.setAttribute('role', 'tab');
            btn.setAttribute('aria-selected', String(tab.id === state.activeTab));
            btn.textContent = lang === 'en' ? tab.labelEn : tab.labelVi;
            btn.addEventListener('click', () => {
                state.activeTab = tab.id;
                renderSuggestPanel();
            });
            els.suggestTabs.appendChild(btn);
        });

        const currentTab = TABS.find((tb) => tb.id === state.activeTab) || TABS[0];
        els.suggestList.replaceChildren();
        currentTab.items.forEach((item) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'rf-chat-suggest-item';
            btn.disabled = state.isSending;

            const span = document.createElement('span');
            span.textContent = lang === 'en' ? item.en : item.vi;

            const icon = document.createElement('i');
            icon.className = 'bi bi-arrow-up-right text-muted';

            btn.append(span, icon);
            btn.addEventListener('click', () => {
                setSuggestOpen(false);
                sendMessage(item.vi, lang === 'en' ? item.en : item.vi);
            });
            els.suggestList.appendChild(btn);
        });
    };

    const buildRoomCard = (room) => {
        const card = document.createElement('div');
        card.className = 'rf-chat-room-card';

        const title = document.createElement('p');
        title.className = 'rf-chat-room-card__title';
        title.textContent = (room.moTa || '').trim() || ('#' + room.id);
        card.appendChild(title);

        const meta = document.createElement('div');
        meta.className = 'rf-chat-room-card__meta';

        const price = document.createElement('span');
        price.className = 'rf-chat-room-card__price';
        price.textContent = formatPrice(room.gia);
        meta.appendChild(price);

        const status = statusBadgeInfo(room.trangThai);
        const statusEl = document.createElement('span');
        statusEl.className = status.cls;
        statusEl.textContent = status.label;
        meta.appendChild(statusEl);

        if (room.diaChi) {
            const sep = document.createElement('span');
            sep.textContent = '·';
            const addr = document.createElement('span');
            addr.textContent = room.diaChi;
            meta.append(sep, addr);
        }
        card.appendChild(meta);

        const bottom = document.createElement('div');
        bottom.className = 'rf-chat-room-card__bottom';

        const distVal = Number(room.khoangCach);
        if (Number.isFinite(distVal) && distVal > 0) {
            const dist = document.createElement('span');
            dist.className = 'rf-chat-room-card__dist';
            const pin = document.createElement('i');
            pin.className = 'bi bi-geo-alt-fill';
            const distTxt = document.createElement('span');
            distTxt.textContent = `${t('fromSchool')} ~${distVal.toFixed(1)} km`;
            dist.append(pin, distTxt);
            bottom.appendChild(dist);
        }

        const link = document.createElement('a');
        link.className = 'rf-chat-detail-btn';
        link.href = `${detailBase}/${encodeURIComponent(String(room.id || ''))}`;
        link.textContent = t('viewDetail');
        bottom.appendChild(link);

        card.appendChild(bottom);
        return card;
    };

    const resolveBotText = (msg) => {
        if (msg.textKey) return t(msg.textKey);
        if (msg.text) {
            if (lang !== 'en') return msg.text;
            const m = /^Tìm thấy (\d+) phòng phù hợp với mô tả của bạn\.$/.exec(msg.text);
            if (m) return `Found ${m[1]} room(s) matching your description.`;
            const map = {
                'Không có phòng khớp 100% mọi tiêu chí, hệ thống gợi ý các phòng gần nhất với nhu cầu của bạn:':
                    'No room matched 100% of your criteria; here are the closest suggestions for your needs:',
                'Hiện hệ thống chưa có phòng trọ nào đang mở cho thuê.':
                    'There are currently no rooms open for rent in the system.'
            };
            return map[msg.text] || msg.text;
        }
        if (msg.rooms && msg.rooms.length > 0) {
            return `${t('foundPrefix')} ${msg.rooms.length} ${t('roomUnit')}`;
        }
        return '';
    };

    const streamTextInto = (el, fullText, onDone) => {
        const words = fullText.split(/(\s+)/);
        if (words.length <= 1) {
            el.textContent = fullText;
            onDone();
            return;
        }
        let idx = 0;
        const step = Math.max(1, Math.ceil(words.length / 26));
        const timer = window.setInterval(() => {
            idx = Math.min(words.length, idx + step);
            el.textContent = words.slice(0, idx).join('');
            scrollToBottom(true);
            if (idx >= words.length) {
                window.clearInterval(timer);
                onDone();
            }
        }, 28);
    };

    const appendQuickReplies = (container, suggestions) => {
        if (!suggestions || suggestions.length === 0) return;
        const wrap = document.createElement('div');
        wrap.className = 'rf-chat-quick-replies';
        suggestions.slice(0, 4).forEach((viPrompt) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'rf-chat-quick-btn';
            btn.disabled = state.isSending;

            const label = document.createElement('span');
            label.textContent = displayPrompt(viPrompt);

            const arrow = document.createElement('i');
            arrow.className = 'bi bi-chevron-right';

            btn.append(label, arrow);
            btn.addEventListener('click', () => {
                setSuggestOpen(false);
                sendMessage(viPrompt, displayPrompt(viPrompt));
            });
            wrap.appendChild(btn);
        });
        container.appendChild(wrap);
    };

    const appendRoomsToBubble = (bubble, msg) => {
        if (msg.lyDoCaNhanHoa) {
            const reason = document.createElement('div');
            reason.className = 'rf-chat-note-blue';
            const icon = document.createElement('i');
            icon.className = 'bi bi-person-check-fill';
            const txt = document.createElement('span');
            txt.textContent = msg.lyDoCaNhanHoa;
            reason.append(icon, txt);
            bubble.appendChild(reason);
        }
        if (!msg.rooms || msg.rooms.length === 0) return;
        const list = document.createElement('div');
        list.className = 'rf-chat-rooms';
        msg.rooms.forEach((room) => list.appendChild(buildRoomCard(room)));
        bubble.appendChild(list);
    };

    const renderMessages = (instantScroll) => {
        els.messages.replaceChildren();
        updateResetVisibility();

        state.messages.forEach((msg) => {
            const wrapper = document.createElement('div');
            if (msg.role === 'user') {
                wrapper.className = 'rf-chat-msg rf-chat-msg--user';
                const bubble = document.createElement('div');
                bubble.className = 'rf-chat-bubble rf-chat-bubble--user';
                bubble.textContent = msg.text || '';
                wrapper.appendChild(bubble);
                els.messages.appendChild(wrapper);
                return;
            }

            wrapper.className = 'rf-chat-msg rf-chat-msg--bot';
            const row = document.createElement('div');
            row.className = 'rf-chat-msg__row';

            const avatar = document.createElement('span');
            avatar.className = 'rf-chat-bot-avatar';
            avatar.setAttribute('aria-hidden', 'true');
            const avatarIcon = document.createElement('i');
            avatarIcon.className = 'bi bi-robot';
            avatar.appendChild(avatarIcon);

            const bubble = document.createElement('div');
            bubble.className = 'rf-chat-bubble rf-chat-bubble--bot' + (msg.kind === 'error' ? ' rf-chat-bubble--error' : '');

            if (msg.relaxed || (msg.emptyResult && msg.intent === 'empty' && !msg.text)) {
                const notice = document.createElement('div');
                notice.className = 'rf-chat-note-amber';
                const infoIcon = document.createElement('i');
                infoIcon.className = 'bi bi-info-circle-fill';
                const noticeText = document.createElement('span');
                noticeText.textContent = msg.emptyResult ? t('emptyNotice') : t('relaxedNotice');
                notice.append(infoIcon, noticeText);
                bubble.appendChild(notice);
            }

            const textEl = document.createElement('div');
            const fullText = resolveBotText(msg);

            if (fullText) {
                bubble.appendChild(textEl);
            }

            if (msg.kind === 'error') {
                if (msg.needsAuth) {
                    const loginLink = document.createElement('a');
                    loginLink.className = 'rf-chat-action-btn rf-chat-action-btn--auth';
                    loginLink.href = loginUrl;
                    loginLink.textContent = t('signIn');
                    bubble.appendChild(loginLink);
                } else if (msg.queryVi) {
                    const retryBtn = document.createElement('button');
                    retryBtn.type = 'button';
                    retryBtn.className = 'rf-chat-action-btn';
                    const retryIcon = document.createElement('i');
                    retryIcon.className = 'bi bi-arrow-clockwise';
                    const retryLabel = document.createElement('span');
                    retryLabel.textContent = t('retry');
                    retryBtn.append(retryIcon, retryLabel);
                    retryBtn.addEventListener('click', () => {
                        sendMessage(msg.queryVi, displayPrompt(msg.queryVi), msg.id);
                    });
                    bubble.appendChild(retryBtn);
                }
            }

            row.append(avatar, bubble);
            wrapper.appendChild(row);
            els.messages.appendChild(wrapper);

            const finalizeExtras = () => {
                appendRoomsToBubble(bubble, msg);
                appendQuickReplies(wrapper, msg.suggestions);
                scrollToBottom(true);
            };

            if (msg.shouldAnimate && fullText) {
                msg.shouldAnimate = false;
                streamTextInto(textEl, fullText, finalizeExtras);
            } else {
                if (fullText) textEl.textContent = fullText;
                finalizeExtras();
            }
        });

        if (state.isSending) {
            const typingWrap = document.createElement('div');
            typingWrap.className = 'rf-chat-msg rf-chat-msg--bot';
            const row = document.createElement('div');
            row.className = 'rf-chat-msg__row';

            const avatar = document.createElement('span');
            avatar.className = 'rf-chat-bot-avatar';
            const avatarIcon = document.createElement('i');
            avatarIcon.className = 'bi bi-robot';
            avatar.appendChild(avatarIcon);

            const bubble = document.createElement('div');
            bubble.className = 'rf-chat-bubble rf-chat-bubble--bot rf-chat-typing';
            const spinner = document.createElement('span');
            spinner.className = 'rf-chat-spinner';
            const label = document.createElement('span');
            label.textContent = t('searching');
            bubble.append(spinner, label);

            row.append(avatar, bubble);
            typingWrap.appendChild(row);
            els.messages.appendChild(typingWrap);
        }

        scrollToBottom(instantScroll);
    };

    const setSendingState = (sending) => {
        state.isSending = sending;
        els.sendBtn.disabled = sending;
        els.input.disabled = sending;
        els.suggestToggle.disabled = sending;
    };

    const buildRecentHistoryPayload = () => {
        return state.messages
            .filter((m) => m.id !== 'greet' && m.kind !== 'error')
            .slice(-6)
            .map((m) => ({
                role: m.role === 'user' ? 'user' : 'assistant',
                text: resolveBotText(m).slice(0, 220)
            }))
            .filter((x) => x.text);
    };

    const sendMessage = async (apiQueryVi, displayUserText, replaceErrorId) => {
        const moTa = (apiQueryVi || '').trim();
        if (!moTa || state.isSending) return;

        const lichSuPayload = buildRecentHistoryPayload();

        if (replaceErrorId) {
            state.messages = state.messages.filter((m) => m.id !== replaceErrorId);
        } else {
            state.messages.push({
                id: 'u_' + Date.now() + '_' + Math.random().toString(16).slice(2, 6),
                role: 'user',
                kind: 'text',
                text: (displayUserText || moTa).trim()
            });
        }

        const localMatch = classifyLocal(moTa);
        if (localMatch) {
            state.messages.push({
                id: 'b_' + Date.now(),
                role: 'bot',
                kind: 'local',
                intent: 'faq',
                textKey: localMatch.replyKey,
                rooms: [],
                suggestions: buildFallbackSuggestions(),
                shouldAnimate: true
            });
            saveHistory();
            renderMessages(false);
            return;
        }

        const myToken = ++state.requestToken;
        if (state.activeAbort) {
            try { state.activeAbort.abort(); } catch (_) { }
        }
        const controller = new AbortController();
        state.activeAbort = controller;
        const timeoutId = window.setTimeout(() => controller.abort(), 30000);

        setSendingState(true);
        renderSuggestPanel();
        saveHistory();
        renderMessages(false);

        try {
            const payload = {
                moTa: moTa,
                lichSu: lichSuPayload,
                lastRoomIds: state.lastRoomIds.length > 0 ? state.lastRoomIds : null,
                lastTruongKey: state.lastTruongKey || null,
                lastKhuVuc: state.lastKhuVuc && state.lastKhuVuc.length > 0 ? state.lastKhuVuc : null
            };

            const response = await fetch('/api/rooms/ai-search', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'Accept': 'application/json',
                    'Accept-Language': lang === 'en' ? 'en-US,en;q=0.9' : 'vi-VN,vi;q=0.9'
                },
                body: JSON.stringify(payload),
                signal: controller.signal
            });

            if (myToken !== state.requestToken) return;

            if (response.status === 401) {
                state.messages.push({
                    id: 'e_' + Date.now(),
                    role: 'bot',
                    kind: 'error',
                    intent: 'error',
                    textKey: 'authRequired',
                    needsAuth: true,
                    suggestions: buildFallbackSuggestions(),
                    shouldAnimate: true
                });
                return;
            }

            if (!response.ok) {
                let errMsg = t('networkError');
                try {
                    const errJson = await response.json();
                    if (errJson && errJson.message) errMsg = String(errJson.message);
                } catch (_) { }
                state.messages.push({
                    id: 'e_' + Date.now(),
                    role: 'bot',
                    kind: 'error',
                    intent: 'error',
                    text: errMsg,
                    queryVi: moTa,
                    suggestions: buildFallbackSuggestions(),
                    shouldAnimate: true
                });
                return;
            }

            const data = await response.json();
            if (myToken !== state.requestToken) return;

            const rooms = Array.isArray(data.danhSachPhong) ? data.danhSachPhong : [];
            const criteria = Array.isArray(data.cacTieuChi) ? data.cacTieuChi : [];
            const thongBao = String(data.thongBao || '').trim();
            const intent = String(data.intent || 'search');
            const backendSuggestions = Array.isArray(data.goiY) ? data.goiY.filter(Boolean).slice(0, 4) : [];
            const lyDo = data.lyDoCaNhanHoa ? String(data.lyDoCaNhanHoa).trim() : '';

            if (rooms.length === 0 && thongBao === 'Không thể hoàn tất tìm kiếm AI lúc này, vui lòng thử lại sau.') {
                state.messages.push({
                    id: 'e_' + Date.now(),
                    role: 'bot',
                    kind: 'error',
                    intent: 'error',
                    textKey: 'serverFallbackError',
                    queryVi: moTa,
                    suggestions: backendSuggestions.length > 0 ? backendSuggestions : buildFallbackSuggestions(),
                    shouldAnimate: true
                });
                return;
            }

            if (rooms.length > 0) {
                state.lastRoomIds = rooms.map((r) => Number(r.id)).filter((id) => Number.isFinite(id) && id > 0).slice(0, 15);
            }
            if (data.lastTruongKey) {
                state.lastTruongKey = String(data.lastTruongKey);
            }
            if (Array.isArray(data.lastKhuVuc) && data.lastKhuVuc.length > 0) {
                state.lastKhuVuc = data.lastKhuVuc.map(String);
            }

            const relaxed = criteria.includes('Đã nới lỏng tiêu chí') ||
                thongBao.startsWith('Không có phòng khớp 100%');
            const duplicateNotice = relaxed && thongBao.startsWith('Không có phòng khớp 100%');

            state.messages.push({
                id: 'b_' + Date.now(),
                role: 'bot',
                kind: 'ai',
                intent: intent,
                text: duplicateNotice ? '' : thongBao,
                lyDoCaNhanHoa: lyDo,
                relaxed: relaxed && rooms.length > 0,
                emptyResult: rooms.length === 0 && intent === 'empty',
                rooms: rooms,
                suggestions: backendSuggestions.length > 0 ? backendSuggestions : buildFallbackSuggestions(),
                shouldAnimate: true
            });
        } catch (_) {
            if (myToken !== state.requestToken) return;
            state.messages.push({
                id: 'e_' + Date.now(),
                role: 'bot',
                kind: 'error',
                intent: 'error',
                textKey: 'networkError',
                queryVi: moTa,
                suggestions: buildFallbackSuggestions(),
                shouldAnimate: true
            });
        } finally {
            window.clearTimeout(timeoutId);
            if (state.activeAbort === controller) {
                state.activeAbort = null;
            }
            if (myToken === state.requestToken) {
                setSendingState(false);
                renderSuggestPanel();
                saveHistory();
                renderMessages(false);
            }
        }
    };

    const openDrawer = () => {
        drawer.classList.add('is-open');
        drawer.setAttribute('aria-hidden', 'false');
        launcher.classList.add('is-hidden');
        launcher.setAttribute('aria-expanded', 'true');
        syncVisualViewport();
        scrollToBottom(true);
        window.setTimeout(() => {
            if (!state.isSending) els.input.focus();
        }, 120);
    };

    const closeDrawer = () => {
        setSuggestOpen(false);
        drawer.classList.remove('is-open');
        drawer.setAttribute('aria-hidden', 'true');
        launcher.classList.remove('is-hidden');
        launcher.setAttribute('aria-expanded', 'false');
    };

    const resetConversation = () => {
        state.requestToken++;
        if (state.activeAbort) {
            try { state.activeAbort.abort(); } catch (_) { }
            state.activeAbort = null;
        }
        setSendingState(false);
        setSuggestOpen(false);
        state.lastRoomIds = [];
        state.lastTruongKey = null;
        state.lastKhuVuc = null;
        state.messages = [createGreetingMsg()];
        saveHistory();
        renderSuggestPanel();
        renderMessages(true);
    };

    const syncVisualViewport = () => {
        if (!window.visualViewport || window.innerWidth > 640) {
            drawer.classList.remove('has-vv');
            drawer.style.removeProperty('--rf-chat-vv-height');
            drawer.style.removeProperty('--rf-chat-vv-bottom');
            return;
        }
        const vv = window.visualViewport;
        const availHeight = Math.max(260, Math.min(560, Math.floor(vv.height - 16)));
        const keyboardOffset = Math.max(8, Math.floor(window.innerHeight - vv.height - vv.offsetTop + 8));
        drawer.classList.add('has-vv');
        drawer.style.setProperty('--rf-chat-vv-height', availHeight + 'px');
        drawer.style.setProperty('--rf-chat-vv-bottom', keyboardOffset + 'px');
    };

    launcher.addEventListener('click', openDrawer);
    els.closeBtn.addEventListener('click', closeDrawer);
    els.resetBtn.addEventListener('click', resetConversation);

    els.suggestToggle.addEventListener('click', () => {
        setSuggestOpen(!state.suggestOpen);
    });

    els.form.addEventListener('submit', (e) => {
        e.preventDefault();
        const value = els.input.value.trim();
        if (!value || state.isSending) return;
        els.input.value = '';
        setSuggestOpen(false);
        sendMessage(value, value);
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape' && drawer.classList.contains('is-open')) {
            if (state.suggestOpen) {
                setSuggestOpen(false);
            } else {
                closeDrawer();
            }
        }
    });

    if (window.visualViewport) {
        window.visualViewport.addEventListener('resize', syncVisualViewport);
        window.visualViewport.addEventListener('scroll', syncVisualViewport);
    }
    window.addEventListener('resize', syncVisualViewport);

    loadHistory();
    renderSuggestPanel();
    renderMessages(true);
})();
