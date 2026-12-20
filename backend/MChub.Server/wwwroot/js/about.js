/* MChub about page. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;

  const MEMBERS = [
    { role: "about.role.art", name: "HLYOYO", desc: "about.member.hlyoyo", hue: 18, tag: "about.tag.art" },
    { role: "about.role.dev", name: "MRRKY", desc: "about.member.mrrky", hue: 200, tag: "about.tag.dev" },
    { role: "about.role.pr", name: "xiaoxiao_maodie", desc: "about.member.xiaoxiao", hue: 320, tag: "about.tag.pr" },
    { role: "about.role.copy", name: "一定是米**干的", desc: "about.member.mi", hue: 45, tag: "about.tag.copy" },
    { role: "about.role.dev", name: "铝合金", desc: "about.member.lvhejin", hue: 150, tag: "about.tag.dev" },
    { role: "about.role.boss", name: "kuaite15", desc: "about.member.kuaite", hue: 268, tag: "about.tag.boss" },
  ];
  const VALUES = ["discover", "ask", "solve", "free", "open"];

  function sectionHead(eyebrowKey, titleKey, subKey) {
    return (
      '<div class="about-sec-head">' +
      '<div class="eyebrow">' + esc(t(eyebrowKey)) + "</div>" +
      '<h2 class="about-sec-title">' + esc(t(titleKey)) + "</h2>" +
      (subKey ? '<p class="about-sec-sub">' + esc(t(subKey)) + "</p>" : "") +
      "</div>"
    );
  }

  function mount(host) {
    host.innerHTML =
      '<div class="about-page">' +
      '<section class="about-hero">' +
      '<div class="about-hero-glow"></div>' +
      '<div class="about-hero-main">' +
      '<div class="eyebrow">' + icon("sparkles", 13) + "<span>" + esc(t("about.eyebrow")) + "</span></div>" +
      '<h1 class="about-hero-title">' + esc(t("about.title")) + "</h1>" +
      '<p class="about-hero-sub">' + esc(t("about.sub")) + "</p>" +
      '<div class="about-hero-chips">' +
      '<span class="chip chip-accent">' + icon("star", 11) + "<span>" + esc(t("about.chip.opensource")) + "</span></span>" +
      '<span class="chip">' + icon("sparkles", 11) + "<span>" + esc(t("about.chip.ai")) + "</span></span>" +
      '<span class="chip">' + icon("shield", 11) + "<span>" + esc(t("about.chip.pcl")) + "</span></span>" +
      '<span class="chip">' + esc(MC.consts.APP_VERSION) + "</span>" +
      "</div>" +
      "</div>" +
      '<div class="about-hero-mark" aria-hidden="true"><span>M</span></div>' +
      "</section>" +

      '<section class="about-grid">' +
      '<article class="card about-card about-intro">' +
      '<div class="card-head"><div class="card-title">' + icon("info", 17) + "<span>" + esc(t("about.introTitle")) + "</span></div></div>" +
      '<div class="card-body"><p>' + esc(t("about.intro1")) + "</p><p>" + esc(t("about.intro2")) + "</p><p>" + esc(t("about.intro3")) + "</p></div>" +
      "</article>" +
      '<article class="card about-card about-values">' +
      '<div class="card-head"><div class="card-title">' + icon("heart", 17) + "<span>" + esc(t("about.valuesTitle")) + "</span></div></div>" +
      '<div class="card-body"><p class="about-values-line">' + esc(t("about.valuesLine")) + "</p>" +
      '<div class="about-value-grid">' +
      VALUES.map(
        (v, i) =>
          '<div class="about-value"><span class="about-value-num">' + (i + 1) + "</span><span class=\"about-value-main\"><span class=\"about-value-name\">" + esc(t("about.value." + v + ".name")) + "</span><span class=\"about-value-desc\">" + esc(t("about.value." + v + ".desc")) + "</span></span></div>"
      ).join("") +
      "</div></div></article>" +
      '<article class="card about-card about-wish">' +
      '<div class="card-head"><div class="card-title">' + icon("star", 17) + "<span>" + esc(t("about.wishTitle")) + "</span></div></div>" +
      '<div class="card-body"><p class="about-quote">' + esc(t("about.wishBody")) + "</p></div>" +
      "</article>" +
      '<article class="card about-card about-leader">' +
      '<div class="card-head"><div class="card-title">' + icon("shield", 17) + "<span>" + esc(t("about.leaderTitle")) + "</span></div></div>" +
      '<div class="card-body"><p class="about-quote about-quote-accent">' + esc(t("about.leaderBody")) + "</p></div>" +
      "</article>" +
      "</section>" +

      '<section class="about-members">' +
      sectionHead("about.membersEyebrow", "about.membersTitle", "about.membersSub") +
      '<div class="about-member-grid">' +
      MEMBERS.map(
        (m) =>
          '<article class="card about-member" style="--hue:' + m.hue + '">' +
          '<span class="about-member-avatar">' + esc(m.name.slice(0, 1).toUpperCase()) + "</span>" +
          '<div class="about-member-main">' +
          '<div class="about-member-name">' + esc(m.name) + "</div>" +
          '<div class="about-member-role">' + icon("tag", 11) + "<span>" + esc(t(m.role)) + "</span></div>" +
          '<p class="about-member-desc">' + esc(t(m.desc)) + "</p>" +
          "</div>" +
          "</article>"
      ).join("") +
      "</div>" +
      "</section>" +

      '<section class="about-egg">' +
      '<article class="card about-egg-card">' +
      '<div class="about-egg-head"><span class="about-egg-tag">' + icon("gift", 13) + "<span>" + esc(t("about.eggLabel")) + "</span></span>" +
      '<span class="about-egg-note">' + esc(t("about.eggNote")) + "</span></div>" +
      '<div class="about-egg-body">' +
      '<h2 class="about-egg-title">' + esc(t("about.eggTitle")) + "</h2>" +
      '<p class="about-egg-text">' + esc(t("about.eggBody")) + "</p>" +
      '<p class="about-egg-text about-egg-text-dim">' + esc(t("about.eggBody2")) + "</p>" +
      "</div>" +
      "</article>" +
      "</section>" +

      '<section class="about-thanks">' +
      sectionHead("about.thanksEyebrow", "about.thanksTitle", "about.thanksSub") +
      '<div class="about-thanks-grid">' +
      '<article class="card about-thank"><span class="about-thank-ic">' + icon("shield", 20) + '</span><div class="about-thank-main"><div class="about-thank-title">' + esc(t("about.thanks.pclTitle")) + "</div><p>" + esc(t("about.thanks.pclBody")) + "</p></div></article>" +
      '<article class="card about-thank"><span class="about-thank-ic">' + icon("sparkles", 20) + '</span><div class="about-thank-main"><div class="about-thank-title">' + esc(t("about.thanks.aiTitle")) + "</div><p>" + esc(t("about.thanks.aiBody")) + "</p></div></article>" +
      '<article class="card about-thank"><span class="about-thank-ic">' + icon("users", 20) + '</span><div class="about-thank-main"><div class="about-thank-title">' + esc(t("about.thanks.communityTitle")) + "</div><p>" + esc(t("about.thanks.communityBody")) + "</p></div></article>" +
      "</div>" +
      "</section>" +

      '<footer class="about-foot">' +
      '<span class="about-foot-brand"><span class="about-foot-mark">M</span>MChub ' + esc(MC.consts.APP_VERSION) + "</span>" +
      '<span class="about-foot-dot"></span>' +
      '<span>' + esc(t("about.foot", { version: MC.consts.APP_VERSION })) + "</span>" +
      "</footer>" +
      "</div>";

    const cleanups = [];
    return {
      cleanup() {
        cleanups.splice(0).forEach((fn) => fn());
      },
    };
  }

  MC.pages = MC.pages || {};
  MC.pages["about"] = { titleKey: "nav.about", mount: mount };
})();
