package com.douyinremote.app;

import android.Manifest;
import android.app.Activity;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothManager;
import android.bluetooth.BluetoothServerSocket;
import android.bluetooth.BluetoothSocket;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.util.Log;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.Window;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.annotation.NonNull;
import androidx.appcompat.app.AppCompatActivity;
import androidx.appcompat.app.AlertDialog;
import androidx.core.content.ContextCompat;
import androidx.core.graphics.Insets;
import androidx.core.view.ViewCompat;
import androidx.core.view.WindowCompat;
import androidx.core.view.WindowInsetsCompat;
import androidx.core.view.WindowInsetsControllerCompat;

import com.google.android.material.button.MaterialButton;
import com.google.android.material.card.MaterialCardView;
import com.google.android.material.dialog.MaterialAlertDialogBuilder;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Bluetooth Classic SPP remote. Since v1.2 the PHONE is the RFCOMM server and the
 * Windows helper initiates the connection. Windows' RFCOMM server advertisement was
 * not discoverable from the real Android phone, while Android's SPP server is standard.
 */
public class MainActivity extends AppCompatActivity {

    public static final UUID SERVICE_UUID =
            UUID.fromString("00001101-0000-1000-8000-00805F9B34FB");

    private static final String TAG = "DouyinRemote";
    private static final String SERVICE_NAME = "DouyinRemote";
    private static final int REQ_CONNECT = 41;
    private static final String FEEDBACK_DEFAULT = "点按下方按钮";
    private static final String[] SHORTCUT_ACTIONS =
            {"FEATURED", "RECOMMEND", "MESSAGES", "FOLLOWING", "FRIENDS", "MINE"};
    private static final String[] SHORTCUT_LABELS =
            {"精选", "推荐", "消息", "关注", "朋友", "我的"};
    private static final int[] SHORTCUT_ICONS = {
            R.drawable.ic_home, R.drawable.ic_recommend, R.drawable.ic_message,
            R.drawable.ic_follow, R.drawable.ic_friends, R.drawable.ic_person};
    private static final String[] SHORTCUT_COLORS =
            {"#25F4EE", "#FE2C55", "#6EB8FF", "#B59CFF", "#FFB26B", "#FFD166"};

    private enum State { DISCONNECTED, WAITING, CONNECTED }

    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final ExecutorService mouseWorker = Executors.newSingleThreadExecutor();
    private final Object socketLock = new Object();

    private BluetoothAdapter adapter;
    private ActivityResultLauncher<Intent> enableBluetoothLauncher;

    private MaterialCardView cardConnection;
    private View statusDot;
    private TextView tvConnectionTitle;
    private TextView tvConnectionDetail;
    private MaterialButton btnConnect;
    private TextView tvSpeed;
    private TextView tvFeedback;
    private MaterialCardView tabRemote;
    private MaterialCardView tabTouchpad;
    private TextView tabRemoteLabel;
    private TextView tabTouchpadLabel;
    private View remoteContent;
    private View touchpadContent;
    private TouchpadView touchpadView;
    private TextView tvTouchpadHint;
    private MaterialCardView dragButton;
    private TextView dragButtonLabel;
    private boolean dragHeld;
    private int activeTab;
    private Boolean mouseArmed;
    private int pendingDx;
    private int pendingDy;
    private int pendingWheel;
    private boolean mouseFlushScheduled;

    private volatile State state = State.DISCONNECTED;
    private volatile int generation = 0;
    private volatile BluetoothServerSocket serverSocket;
    private volatile BluetoothSocket socket;
    private volatile OutputStream output;
    private String lastError = "";
    private String selectedSpeed = "1.0";

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_main);

        BluetoothManager bm = (BluetoothManager) getSystemService(Context.BLUETOOTH_SERVICE);
        adapter = bm == null ? null : bm.getAdapter();

        bindViews();
        buildShortcutGrid();
        buildPlaybackControls();
        buildTouchpadButtons();
        setupWindow();
        setupActions();
        setupTabs();

        enableBluetoothLauncher = registerForActivityResult(
                new ActivityResultContracts.StartActivityForResult(),
                result -> {
                    if (result.getResultCode() == Activity.RESULT_OK) {
                        startWaiting();
                    } else {
                        lastError = "蓝牙还没有开启，开启后再点“开启等待连接”";
                        updateConnectionUi();
                    }
                });

        updateConnectionUi();
        setFeedback(FEEDBACK_DEFAULT, false);
    }

    private void bindViews() {
        cardConnection = findViewById(R.id.cardConnection);
        statusDot = findViewById(R.id.statusDot);
        tvConnectionTitle = findViewById(R.id.tvConnectionTitle);
        tvConnectionDetail = findViewById(R.id.tvConnectionDetail);
        btnConnect = findViewById(R.id.btnConnect);
        tvFeedback = findViewById(R.id.tvFeedback);
        tabRemote = findViewById(R.id.tabRemote);
        tabTouchpad = findViewById(R.id.tabTouchpad);
        tabRemoteLabel = findViewById(R.id.tabRemoteLabel);
        tabTouchpadLabel = findViewById(R.id.tabTouchpadLabel);
        remoteContent = findViewById(R.id.remoteContent);
        touchpadContent = findViewById(R.id.touchpadContent);
        touchpadView = findViewById(R.id.touchpadView);
        tvTouchpadHint = findViewById(R.id.tvTouchpadHint);
    }

    private void setupWindow() {
        Window window = getWindow();
        WindowCompat.setDecorFitsSystemWindows(window, false);
        window.setStatusBarColor(Color.TRANSPARENT);
        window.setNavigationBarColor(Color.parseColor("#0B0B11"));
        WindowInsetsControllerCompat controller =
                new WindowInsetsControllerCompat(window, window.getDecorView());
        controller.setAppearanceLightStatusBars(false);
        controller.setAppearanceLightNavigationBars(false);

        View root = findViewById(R.id.scrollRoot);
        ViewCompat.setOnApplyWindowInsetsListener(root, (view, insets) -> {
            Insets bars = insets.getInsets(WindowInsetsCompat.Type.systemBars());
            view.setPadding(0, bars.top + dp(4), 0, bars.bottom + dp(8));
            return insets;
        });
        ViewCompat.requestApplyInsets(root);
    }

    private void setupActions() {
        btnConnect.setOnClickListener(v -> {
            if (state == State.WAITING) {
                stopEverything();
                setFeedback("已停止等待", false);
            } else if (state == State.CONNECTED) {
                stopEverything();
                setFeedback("已断开蓝牙连接", false);
            } else {
                requestBluetoothAndStart();
            }
        });
        findViewById(R.id.btnDisconnect).setVisibility(View.GONE);

        findViewById(R.id.btnWindowFullscreen).setOnClickListener(v -> {
            tap(v);
            sendCommand("WINDOW_FULLSCREEN");
        });
        findViewById(R.id.btnWindowMenu).setOnClickListener(v -> {
            tap(v);
            showWindowMenu();
        });
        findViewById(R.id.btnHelp).setOnClickListener(v -> showHelpDialog());
        findViewById(R.id.btnWindowFullscreen).setContentDescription("窗口全屏，点一下进入，再点一下退出");
        findViewById(R.id.btnWindowMenu).setContentDescription("窗口控制菜单");
    }

    private void setupTabs() {
        tabRemote.setOnClickListener(v -> {
            tap(v);
            selectTab(0);
        });
        tabTouchpad.setOnClickListener(v -> {
            tap(v);
            selectTab(1);
        });
        touchpadView.setListener(new TouchpadView.Listener() {
            @Override
            public void onMove(int dx, int dy) {
                queueMouseMove(dx, dy);
            }

            @Override
            public void onWheel(int delta) {
                queueWheel(delta);
            }

            @Override
            public void onLeftClick() {
                sendTouchpadCommand("MOUSE_CLICK left");
            }

            @Override
            public void onRightClick() {
                sendTouchpadCommand("MOUSE_CLICK right");
            }
        });
        selectTab(0);
    }

    private void selectTab(int tab) {
        if (activeTab != tab && dragHeld) {
            sendTouchpadCommand("MOUSE_UP left");
            dragHeld = false;
            updateDragUi();
        }
        activeTab = tab;
        boolean remote = tab == 0;
        remoteContent.setVisibility(remote ? View.VISIBLE : View.GONE);
        touchpadContent.setVisibility(remote ? View.GONE : View.VISIBLE);
        styleTab(tabRemote, tabRemoteLabel, remote);
        styleTab(tabTouchpad, tabTouchpadLabel, !remote);
        resetTouchpadGesture();
        ScrollView scroll = findViewById(R.id.scrollRoot);
        scroll.post(() -> scroll.scrollTo(0, 0));
        if (!remote && state == State.CONNECTED) {
            mouseArmed = null;
            sendCommand("MOUSE_STATUS");
        }
        updateTouchpadHint();
    }

    private void resetTouchpadGesture() {
        if (touchpadView != null) touchpadView.resetGesture();
        pendingDx = 0;
        pendingDy = 0;
        pendingWheel = 0;
    }

    private void styleTab(MaterialCardView tab, TextView label, boolean selected) {
        tab.setCardBackgroundColor(Color.parseColor(selected ? "#FE2C55" : "#00000000"));
        label.setTextColor(Color.parseColor(selected ? "#FFFFFF" : "#9D9DB6"));
        label.setTypeface(Typeface.create(selected ? "sans-serif-medium" : "sans-serif",
                Typeface.NORMAL));
        tab.setContentDescription(label.getText() + (selected ? "，已选中" : ""));
    }

    private void buildShortcutGrid() {
        LinearLayout grid = findViewById(R.id.shortcutGrid);
        for (int row = 0; row < 2; row++) {
            LinearLayout rowView = new LinearLayout(this);
            rowView.setOrientation(LinearLayout.HORIZONTAL);
            rowView.setBaselineAligned(false);
            LinearLayout.LayoutParams rowParams =
                    new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(82));
            if (row > 0) rowParams.topMargin = dp(9);
            grid.addView(rowView, rowParams);

            for (int col = 0; col < 3; col++) {
                final int index = row * 3 + col;
                final String action = SHORTCUT_ACTIONS[index];
                final String label = SHORTCUT_LABELS[index];
                final int tint = Color.parseColor(SHORTCUT_COLORS[index]);

                MaterialCardView card = new MaterialCardView(this);
                LinearLayout.LayoutParams cardParams =
                        new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f);
                if (col > 0) cardParams.setMarginStart(dp(9));
                card.setLayoutParams(cardParams);
                card.setCardBackgroundColor(Color.parseColor("#181824"));
                card.setRadius(dp(20));
                card.setStrokeColor(Color.parseColor("#2D2D40"));
                card.setStrokeWidth(dp(1));
                card.setCardElevation(0f);
                card.setClickable(true);
                card.setFocusable(true);
                card.setRippleColor(ColorStateList.valueOf((tint & 0x00FFFFFF) | 0x33000000));
                card.setContentDescription(label);

                LinearLayout content = new LinearLayout(this);
                content.setOrientation(LinearLayout.VERTICAL);
                content.setGravity(Gravity.CENTER);
                card.addView(content, new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));

                ImageView icon = new ImageView(this);
                icon.setImageResource(SHORTCUT_ICONS[index]);
                icon.setImageTintList(ColorStateList.valueOf(tint));
                content.addView(icon, new LinearLayout.LayoutParams(dp(25), dp(25)));

                TextView title = new TextView(this);
                title.setText(label);
                title.setTextColor(Color.parseColor("#F6F6FB"));
                title.setTextSize(14f);
                title.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
                LinearLayout.LayoutParams titleParams =
                        new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT,
                                LinearLayout.LayoutParams.WRAP_CONTENT);
                titleParams.topMargin = dp(5);
                content.addView(title, titleParams);

                card.setOnClickListener(v -> {
                    tap(v);
                    sendCommand(action);
                });
                rowView.addView(card);
            }
        }
    }

    private void buildPlaybackControls() {
        LinearLayout container = findViewById(R.id.playbackControls);

        // Row 1: prominent play/pause + speed selector on its right.
        LinearLayout topRow = new LinearLayout(this);
        topRow.setOrientation(LinearLayout.HORIZONTAL);
        topRow.setBaselineAligned(false);
        container.addView(topRow, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, dp(98)));

        MaterialCardView play = new MaterialCardView(this);
        play.setLayoutParams(new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.MATCH_PARENT, 1f));
        play.setCardBackgroundColor(Color.parseColor("#FE2C55"));
        play.setRadius(dp(24));
        play.setCardElevation(0f);
        play.setClickable(true);
        play.setFocusable(true);
        play.setRippleColor(ColorStateList.valueOf(Color.parseColor("#55FFFFFF")));
        play.setContentDescription("播放或暂停");
        LinearLayout playContent = new LinearLayout(this);
        playContent.setOrientation(LinearLayout.HORIZONTAL);
        playContent.setGravity(Gravity.CENTER_VERTICAL);
        playContent.setPadding(dp(16), 0, dp(10), 0);
        play.addView(playContent, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));
        ImageView playIcon = new ImageView(this);
        playIcon.setImageResource(R.drawable.ic_play_pause);
        playIcon.setImageTintList(ColorStateList.valueOf(Color.WHITE));
        playIcon.setBackgroundResource(R.drawable.bg_circle_soft_white);
        playIcon.setPadding(dp(12), dp(12), dp(12), dp(12));
        playIcon.setContentDescription("播放或暂停");
        playContent.addView(playIcon, new LinearLayout.LayoutParams(dp(52), dp(52)));
        LinearLayout playTexts = new LinearLayout(this);
        playTexts.setOrientation(LinearLayout.VERTICAL);
        LinearLayout.LayoutParams playTextParams = new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f);
        playTextParams.setMarginStart(dp(12));
        playContent.addView(playTexts, playTextParams);
        TextView playTitle = new TextView(this);
        playTitle.setText("播放 / 暂停");
        playTitle.setTextColor(Color.WHITE);
        playTitle.setTextSize(21f);
        playTitle.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        playTexts.addView(playTitle);
        TextView playHint = new TextView(this);
        playHint.setText("点按切换播放状态");
        playHint.setTextColor(Color.parseColor("#FFE3EA"));
        playHint.setTextSize(11.5f);
        LinearLayout.LayoutParams hintParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        hintParams.topMargin = dp(2);
        playTexts.addView(playHint, hintParams);
        play.setOnClickListener(v -> {
            tap(v);
            sendCommand("TOGGLE_PLAY");
        });
        topRow.addView(play);

        MaterialCardView speed = new MaterialCardView(this);
        LinearLayout.LayoutParams speedParams = new LinearLayout.LayoutParams(
                dp(96), LinearLayout.LayoutParams.MATCH_PARENT);
        speedParams.setMarginStart(dp(10));
        speed.setLayoutParams(speedParams);
        speed.setCardBackgroundColor(Color.parseColor("#20202E"));
        speed.setRadius(dp(24));
        speed.setStrokeColor(Color.parseColor("#343449"));
        speed.setStrokeWidth(dp(1));
        speed.setCardElevation(0f);
        speed.setClickable(true);
        speed.setFocusable(true);
        speed.setRippleColor(ColorStateList.valueOf(Color.parseColor("#33FFFFFF")));
        speed.setContentDescription("倍速调节");
        LinearLayout speedContent = new LinearLayout(this);
        speedContent.setOrientation(LinearLayout.VERTICAL);
        speedContent.setGravity(Gravity.CENTER);
        speed.addView(speedContent, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));
        tvSpeed = new TextView(this);
        tvSpeed.setText(selectedSpeed + "x");
        tvSpeed.setTextColor(Color.parseColor("#F6F6FB"));
        tvSpeed.setTextSize(20f);
        tvSpeed.setGravity(Gravity.CENTER);
        tvSpeed.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        speedContent.addView(tvSpeed);
        TextView speedLabel = new TextView(this);
        speedLabel.setText("倍速");
        speedLabel.setTextColor(Color.parseColor("#A8A8BF"));
        speedLabel.setTextSize(12f);
        speedLabel.setGravity(Gravity.CENTER);
        LinearLayout.LayoutParams speedLabelParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        speedLabelParams.topMargin = dp(1);
        speedContent.addView(speedLabel, speedLabelParams);
        speed.setOnClickListener(v -> {
            tap(v);
            showSpeedMenu();
        });
        topRow.addView(speed);

        // Row 2: previous video, then next video. Tap only; no swipe gestures.
        LinearLayout skipRow = new LinearLayout(this);
        skipRow.setOrientation(LinearLayout.HORIZONTAL);
        skipRow.setBaselineAligned(false);
        LinearLayout.LayoutParams skipRowParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, dp(82));
        skipRowParams.topMargin = dp(10);
        container.addView(skipRow, skipRowParams);
        skipRow.addView(makeSkipButton("上一个视频", R.drawable.ic_arrow_up,
                R.drawable.bg_circle_teal, "SWIPE_DOWN", false));
        skipRow.addView(makeSkipButton("下一个视频", R.drawable.ic_arrow_down,
                R.drawable.bg_circle_coral, "SWIPE_UP", true));

        // Row 3: system volume down / up.
        LinearLayout volumeRow = new LinearLayout(this);
        volumeRow.setOrientation(LinearLayout.HORIZONTAL);
        volumeRow.setBaselineAligned(false);
        LinearLayout.LayoutParams volumeRowParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, dp(48));
        volumeRowParams.topMargin = dp(10);
        container.addView(volumeRow, volumeRowParams);
        volumeRow.addView(makeVolumeButton("音量 +", "VOLUME_UP", false));
        volumeRow.addView(makeVolumeButton("音量 −", "VOLUME_DOWN", true));

        // Row 4: like / comments / favorite / danmaku. Each press toggles the same Douyin action.
        LinearLayout socialRow = new LinearLayout(this);
        socialRow.setOrientation(LinearLayout.HORIZONTAL);
        socialRow.setBaselineAligned(false);
        LinearLayout.LayoutParams socialRowParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, dp(50));
        socialRowParams.topMargin = dp(10);
        container.addView(socialRow, socialRowParams);
        socialRow.addView(makeSocialButton("点赞", R.drawable.ic_like, "#FF7D91",
                "TOGGLE_LIKE", false));
        socialRow.addView(makeSocialButton("评论", R.drawable.ic_comment, "#6EB8FF",
                "TOGGLE_COMMENT", true));
        socialRow.addView(makeSocialButton("收藏", R.drawable.ic_favorite, "#FFD166",
                "TOGGLE_FAVORITE", true));
        socialRow.addView(makeSocialButton("弹幕", R.drawable.ic_danmaku, "#B59CFF",
                "TOGGLE_DANMAKU", true));
    }

    private MaterialCardView makeSocialButton(String label, int iconRes, String color,
                                               String action, boolean marginStart) {
        MaterialCardView card = new MaterialCardView(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.MATCH_PARENT, 1f);
        if (marginStart) params.setMarginStart(dp(8));
        card.setLayoutParams(params);
        card.setCardBackgroundColor(Color.parseColor("#20202E"));
        card.setRadius(dp(18));
        card.setStrokeColor(Color.parseColor("#343449"));
        card.setStrokeWidth(dp(1));
        card.setCardElevation(0f);
        card.setClickable(true);
        card.setFocusable(true);
        card.setRippleColor(ColorStateList.valueOf((Color.parseColor(color) & 0x00FFFFFF) | 0x33000000));
        card.setContentDescription(label + "，点按切换");
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.HORIZONTAL);
        content.setGravity(Gravity.CENTER);
        card.addView(content, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));
        ImageView icon = new ImageView(this);
        icon.setImageResource(iconRes);
        icon.setImageTintList(ColorStateList.valueOf(Color.parseColor(color)));
        icon.setContentDescription(label);
        content.addView(icon, new LinearLayout.LayoutParams(dp(22), dp(22)));
        TextView text = new TextView(this);
        text.setText(label);
        text.setTextColor(Color.parseColor("#F6F6FB"));
        text.setTextSize(14.5f);
        text.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        LinearLayout.LayoutParams textParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        textParams.setMarginStart(dp(7));
        content.addView(text, textParams);
        card.setOnClickListener(v -> {
            tap(v);
            sendCommand(action);
        });
        return card;
    }

    private MaterialCardView makeSkipButton(String label, int iconRes, int circleRes,
                                            String action, boolean marginStart) {
        MaterialCardView card = new MaterialCardView(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.MATCH_PARENT, 1f);
        if (marginStart) params.setMarginStart(dp(10));
        card.setLayoutParams(params);
        card.setCardBackgroundColor(Color.parseColor("#20202E"));
        card.setRadius(dp(22));
        card.setStrokeColor(Color.parseColor("#343449"));
        card.setStrokeWidth(dp(1));
        card.setCardElevation(0f);
        card.setClickable(true);
        card.setFocusable(true);
        card.setRippleColor(ColorStateList.valueOf(Color.parseColor("#33FFFFFF")));
        card.setContentDescription(label);
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.HORIZONTAL);
        content.setGravity(Gravity.CENTER_VERTICAL);
        content.setPadding(dp(10), 0, dp(8), 0);
        card.addView(content, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));
        ImageView icon = new ImageView(this);
        icon.setImageResource(iconRes);
        icon.setBackgroundResource(circleRes);
        icon.setPadding(dp(9), dp(9), dp(9), dp(9));
        icon.setContentDescription(label);
        content.addView(icon, new LinearLayout.LayoutParams(dp(38), dp(38)));
        TextView text = new TextView(this);
        text.setText(label);
        text.setTextColor(Color.parseColor("#F6F6FB"));
        text.setTextSize(16f);
        text.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        LinearLayout.LayoutParams textParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        textParams.setMarginStart(dp(9));
        content.addView(text, textParams);
        card.setOnClickListener(v -> {
            tap(v);
            sendCommand(action);
        });
        return card;
    }

    private MaterialCardView makeVolumeButton(String label, String action, boolean marginStart) {
        MaterialCardView card = new MaterialCardView(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.MATCH_PARENT, 1f);
        if (marginStart) params.setMarginStart(dp(10));
        card.setLayoutParams(params);
        card.setCardBackgroundColor(Color.parseColor("#181824"));
        card.setRadius(dp(18));
        card.setStrokeColor(Color.parseColor("#2D2D40"));
        card.setStrokeWidth(dp(1));
        card.setCardElevation(0f);
        card.setClickable(true);
        card.setFocusable(true);
        card.setRippleColor(ColorStateList.valueOf(Color.parseColor("#3325F4EE")));
        card.setContentDescription(label);
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.HORIZONTAL);
        content.setGravity(Gravity.CENTER);
        card.addView(content, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));
        ImageView icon = new ImageView(this);
        icon.setImageResource(R.drawable.ic_volume);
        icon.setImageTintList(ColorStateList.valueOf(Color.parseColor("#C9C9DD")));
        icon.setContentDescription(label);
        content.addView(icon, new LinearLayout.LayoutParams(dp(22), dp(22)));
        TextView text = new TextView(this);
        text.setText(label);
        text.setTextColor(Color.parseColor("#E8E8F3"));
        text.setTextSize(14f);
        text.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        LinearLayout.LayoutParams textParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        textParams.setMarginStart(dp(7));
        content.addView(text, textParams);
        card.setOnClickListener(v -> {
            tap(v);
            sendCommand(action);
        });
        return card;
    }

    private void buildTouchpadButtons() {
        LinearLayout holder = findViewById(R.id.touchpadButtons);
        LinearLayout row1 = touchpadRow();
        LinearLayout row2 = touchpadRow();
        LinearLayout.LayoutParams row2Params = (LinearLayout.LayoutParams) row2.getLayoutParams();
        row2Params.topMargin = dp(8);
        holder.addView(row1);
        holder.addView(row2);

        MaterialCardView left = makeTouchpadPill(row1, "左键", false);
        left.setOnClickListener(v -> {
            tap(v);
            sendTouchpadCommand("MOUSE_CLICK left");
        });
        MaterialCardView right = makeTouchpadPill(row1, "右键", true);
        right.setOnClickListener(v -> {
            tap(v);
            sendTouchpadCommand("MOUSE_CLICK right");
        });
        MaterialCardView doubleClick = makeTouchpadPill(row1, "双击", true);
        doubleClick.setOnClickListener(v -> {
            tap(v);
            sendTouchpadCommand("MOUSE_CLICK double");
        });

        MaterialCardView wheelUp = makeTouchpadPill(row2, "滚轮 ↑", false);
        wheelUp.setOnClickListener(v -> {
            tap(v);
            queueWheel(120);
        });
        dragButton = makeTouchpadPill(row2, "按住左键", true);
        dragButtonLabel = (TextView) dragButton.getChildAt(0);
        dragButton.setOnClickListener(v -> {
            tap(v);
            toggleDrag();
        });
        MaterialCardView wheelDown = makeTouchpadPill(row2, "滚轮 ↓", true);
        wheelDown.setOnClickListener(v -> {
            tap(v);
            queueWheel(-120);
        });
        updateDragUi();
    }

    private LinearLayout touchpadRow() {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setBaselineAligned(false);
        row.setLayoutParams(new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, dp(48)));
        return row;
    }

    private MaterialCardView makeTouchpadPill(LinearLayout row, String text, boolean marginStart) {
        MaterialCardView card = new MaterialCardView(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                0, LinearLayout.LayoutParams.MATCH_PARENT, 1f);
        if (marginStart) params.setMarginStart(dp(8));
        card.setLayoutParams(params);
        card.setCardBackgroundColor(Color.parseColor("#20202E"));
        card.setRadius(dp(17));
        card.setStrokeColor(Color.parseColor("#343449"));
        card.setStrokeWidth(dp(1));
        card.setCardElevation(0f);
        card.setClickable(true);
        card.setFocusable(true);
        card.setRippleColor(ColorStateList.valueOf(Color.parseColor("#33FFFFFF")));
        card.setContentDescription(text);
        TextView label = new TextView(this);
        label.setText(text);
        label.setTextColor(Color.parseColor("#F6F6FB"));
        label.setTextSize(14f);
        label.setGravity(Gravity.CENTER);
        label.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        card.addView(label, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));
        row.addView(card);
        return card;
    }

    private void toggleDrag() {
        if (dragHeld) {
            sendTouchpadCommand("MOUSE_UP left");
            dragHeld = false;
            updateDragUi();
        } else {
            if (state != State.CONNECTED) {
                Toast.makeText(this, "请先连接手机和电脑", Toast.LENGTH_SHORT).show();
                return;
            }
            sendTouchpadCommand("MOUSE_DOWN left");
            dragHeld = true;
            updateDragUi();
        }
    }

    private void updateDragUi() {
        if (dragButton == null || dragButtonLabel == null) return;
        dragButtonLabel.setText(dragHeld ? "松开左键" : "按住左键");
        dragButton.setContentDescription(dragHeld ? "松开鼠标左键" : "按住鼠标左键拖动");
        dragButton.setCardBackgroundColor(Color.parseColor(dragHeld ? "#FE2C55" : "#20202E"));
        dragButton.setStrokeColor(Color.parseColor(dragHeld ? "#FE2C55" : "#343449"));
        dragButtonLabel.setTextColor(Color.parseColor(dragHeld ? "#FFFFFF" : "#F6F6FB"));
        if (touchpadView != null) touchpadView.setTapsEnabled(!dragHeld);
        updateTouchpadHint();
    }

    private void updateTouchpadHint() {
        if (tvTouchpadHint == null) return;
        String text;
        String color;
        if (dragHeld) {
            text = "正在按住鼠标左键 · 在触摸区滑动完成拖动，完成后点「松开左键」";
            color = "#FFD166";
        } else if (state != State.CONNECTED) {
            text = "尚未连接电脑 · 连接后即可用触控板控制整台电脑鼠标";
            color = "#FFD166";
        } else if (Boolean.TRUE.equals(mouseArmed)) {
            text = "触控板已就绪 · 滑动即可控制整台电脑鼠标";
            color = "#25F4EE";
        } else if (Boolean.FALSE.equals(mouseArmed)) {
            text = "电脑端助手版本较旧 · 请换用 1.5.2 电脑端";
            color = "#FFB3BC";
        } else {
            text = "正在检查电脑端状态…";
            color = "#9696AC";
        }
        tvTouchpadHint.setText(text);
        tvTouchpadHint.setTextColor(Color.parseColor(color));
    }

    private void sendTouchpadCommand(String cmd) {
        if (state != State.CONNECTED) {
            Toast.makeText(this, "请先连接手机和电脑", Toast.LENGTH_SHORT).show();
            return;
        }
        sendCommand(cmd);
    }

    private void queueMouseMove(int dx, int dy) {
        if (state != State.CONNECTED) return;
        pendingDx += dx;
        pendingDy += dy;
        scheduleMouseFlush();
    }

    private void queueWheel(int delta) {
        if (state != State.CONNECTED) return;
        pendingWheel += delta;
        scheduleMouseFlush();
    }

    private void scheduleMouseFlush() {
        if (mouseFlushScheduled) return;
        mouseFlushScheduled = true;
        main.postDelayed(mouseFlushRunnable, 16);
    }

    private final Runnable mouseFlushRunnable = new Runnable() {
        @Override
        public void run() {
            mouseFlushScheduled = false;
            flushMouseInput();
        }
    };

    private void flushMouseInput() {
        if (state != State.CONNECTED) {
            pendingDx = 0;
            pendingDy = 0;
            pendingWheel = 0;
            return;
        }
        int dx = pendingDx;
        int dy = pendingDy;
        int wheel = pendingWheel;
        pendingDx = 0;
        pendingDy = 0;
        pendingWheel = 0;
        int sdx = Math.max(-600, Math.min(600, dx));
        int sdy = Math.max(-600, Math.min(600, dy));
        int swheel = Math.max(-2400, Math.min(2400, wheel));
        pendingDx += dx - sdx;
        pendingDy += dy - sdy;
        pendingWheel += wheel - swheel;
        if (sdx != 0 || sdy != 0) {
            final int mx = sdx;
            final int my = sdy;
            mouseWorker.execute(() -> writeRawLine("MOUSE_MOVE " + mx + " " + my));
        }
        if (swheel != 0) {
            final int mw = swheel;
            mouseWorker.execute(() -> writeRawLine("MOUSE_WHEEL " + mw));
        }
        if (pendingDx != 0 || pendingDy != 0 || pendingWheel != 0) scheduleMouseFlush();
    }

    private void writeRawLine(String line) {
        final int seq = generation;
        synchronized (socketLock) {
            if (seq != generation || state != State.CONNECTED || output == null) return;
            try {
                output.write((line + "\n").getBytes(StandardCharsets.UTF_8));
                output.flush();
            } catch (IOException e) {
                main.post(() -> {
                    if (seq == generation) onConnectionLost(seq, "蓝牙连接已中断");
                });
            }
        }
    }

    private void tap(View view) {
        view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP);
    }

    private boolean hasBluetoothPermission() {
        return Build.VERSION.SDK_INT < Build.VERSION_CODES.S
                || ContextCompat.checkSelfPermission(this, Manifest.permission.BLUETOOTH_CONNECT)
                == PackageManager.PERMISSION_GRANTED;
    }

    private void requestBluetoothAndStart() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S && !hasBluetoothPermission()) {
            requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT}, REQ_CONNECT);
            return;
        }
        continueToStart();
    }

    private void continueToStart() {
        if (adapter == null) {
            lastError = "这台手机不支持经典蓝牙，无法使用遥控";
            updateConnectionUi();
            return;
        }
        if (!adapter.isEnabled()) {
            new MaterialAlertDialogBuilder(this)
                    .setTitle("蓝牙还没打开")
                    .setMessage("开启蓝牙后，「抖控」会在这台手机上等待电脑端来连接。")
                    .setPositiveButton("去开启", (dialog, which) -> {
                        try {
                            enableBluetoothLauncher.launch(new Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE));
                        } catch (Exception e) {
                            openBluetoothSettings();
                        }
                    })
                    .setNegativeButton("取消", null)
                    .show();
            return;
        }
        startWaiting();
    }

    @Override
    public void onRequestPermissionsResult(int requestCode, @NonNull String[] permissions,
                                           @NonNull int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != REQ_CONNECT) return;
        if (hasBluetoothPermission()) {
            continueToStart();
            return;
        }
        lastError = "需要“附近设备”权限才能开启蓝牙等待连接";
        updateConnectionUi();
        new MaterialAlertDialogBuilder(this)
                .setTitle("需要蓝牙权限")
                .setMessage("Android 12 及以上需要“附近设备”权限，才能建立蓝牙连接。")
                .setPositiveButton("去设置", (dialog, which) -> {
                    Intent intent = new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                            Uri.parse("package:" + getPackageName()));
                    startActivity(intent);
                })
                .setNegativeButton("取消", null)
                .show();
    }

    private void startWaiting() {
        if (adapter == null) {
            lastError = "这台手机不支持经典蓝牙，无法使用遥控";
            updateConnectionUi();
            return;
        }
        if (!adapter.isEnabled()) {
            continueToStart();
            return;
        }

        final int seq;
        final BluetoothServerSocket local;
        synchronized (socketLock) {
            if (state == State.WAITING || state == State.CONNECTED) return;
            seq = ++generation;
            closeAllLocked();
            try {
                local = adapter.listenUsingRfcommWithServiceRecord(SERVICE_NAME, SERVICE_UUID);
            } catch (Exception e) {
                state = State.DISCONNECTED;
                lastError = friendlyStartError(e);
                Log.w(TAG, "listenUsingRfcommSocketToServiceRecord failed", e);
                main.post(() -> {
                    updateConnectionUi();
                    setFeedback("开启等待失败 · 点按钮重试", true);
                });
                return;
            }
            serverSocket = local;
            state = State.WAITING;
            lastError = "";
        }
        updateConnectionUi();
        setFeedback("等待电脑端来连接…", false);
        Log.i(TAG, "SPP server listening, UUID=" + SERVICE_UUID);

        worker.execute(() -> {
            BluetoothSocket accepted = null;
            try {
                accepted = local.accept();
                OutputStream out;
                synchronized (socketLock) {
                    if (seq != generation || state != State.WAITING) {
                        closeQuietly(accepted);
                        return;
                    }
                    socket = accepted;
                    out = accepted.getOutputStream();
                    output = out;
                    if (serverSocket == local) {
                        closeServerQuietly(local);
                        serverSocket = null;
                    }
                }
                final int connectedSeq = seq;
                main.post(() -> onConnected(connectedSeq));
                startReader(accepted, seq);
            } catch (Exception e) {
                closeQuietly(accepted);
                if (seq != generation) return;
                Log.w(TAG, "SPP accept failed", e);
                final String reason = friendlyAcceptError(e);
                main.post(() -> onWaitingFailed(seq, reason));
            }
        });
    }

    private void closeAllLocked() {
        output = null;
        BluetoothSocket oldSocket = socket;
        socket = null;
        BluetoothServerSocket oldServer = serverSocket;
        serverSocket = null;
        closeQuietly(oldSocket);
        closeServerQuietly(oldServer);
    }

    private void closeQuietly(BluetoothSocket s) {
        if (s == null) return;
        try {
            s.close();
        } catch (Exception ignored) {
        }
    }

    private void closeServerQuietly(BluetoothServerSocket s) {
        if (s == null) return;
        try {
            s.close();
        } catch (Exception ignored) {
        }
    }

    private String technicalError(Exception e) {
        String raw = e.getClass().getSimpleName();
        if (e.getMessage() != null && !e.getMessage().trim().isEmpty()) {
            raw += ": " + e.getMessage().replace('\n', ' ').replace('\r', ' ');
        }
        return raw.length() > 150 ? raw.substring(0, 150) + "…" : raw;
    }

    private String friendlyStartError(Exception e) {
        if (e instanceof SecurityException) {
            return "没有蓝牙权限，请重新允许“附近设备”权限";
        }
        return "无法开启等待连接。请关闭再打开手机蓝牙后重试；仍失败时在系统蓝牙里取消与电脑的旧配对，重新配对。\n诊断：" + technicalError(e);
    }

    private String friendlyAcceptError(Exception e) {
        String message = e.getMessage() == null ? "" : e.getMessage().toLowerCase();
        if (message.contains("closed") || message.contains("abort")) {
            return "等待连接被中断（蓝牙可能被关闭）。请重新点“开启等待连接”。";
        }
        if (e instanceof SecurityException) {
            return "没有蓝牙权限，请重新允许“附近设备”权限";
        }
        return "电脑端未完成连接。请确认电脑端已点「查找并连接手机」，并选择这台手机后重试。\n诊断：" + technicalError(e);
    }

    private void onConnected(int seq) {
        if (seq != generation) return;
        state = State.CONNECTED;
        lastError = "";
        updateConnectionUi();
        mouseArmed = null;
        if (activeTab == 1) sendCommand("MOUSE_STATUS");
        updateTouchpadHint();
        setFeedback(FEEDBACK_DEFAULT, false);
        Toast.makeText(this, "电脑端已连接", Toast.LENGTH_SHORT).show();
    }

    private void onWaitingFailed(int seq, String reason) {
        if (seq != generation) return;
        synchronized (socketLock) {
            generation++;
            closeAllLocked();
            state = State.DISCONNECTED;
            lastError = reason;
        }
        updateConnectionUi();
        setFeedback("等待连接失败 · 点按钮重试", true);
    }

    private void startReader(BluetoothSocket local, int seq) {
        Thread reader = new Thread(() -> {
            String lostReason = "电脑端已断开连接";
            try (BufferedReader in = new BufferedReader(
                    new InputStreamReader(local.getInputStream(), StandardCharsets.UTF_8))) {
                String line;
                while ((line = in.readLine()) != null) {
                    final String received = line;
                    main.post(() -> handleServerLine(seq, received));
                }
            } catch (IOException e) {
                lostReason = "蓝牙连接已中断";
            }
            if (seq == generation) {
                final String reason = lostReason;
                main.post(() -> onConnectionLost(seq, reason));
            }
        }, "bt-reader-" + seq);
        reader.setDaemon(true);
        reader.start();
    }

    private void handleServerLine(int seq, String line) {
        if (seq != generation || state != State.CONNECTED) return;
        String trimmed = line.trim();
        if (trimmed.startsWith("WELCOME")) return;
        if (trimmed.equals("OK MOUSE_STATUS")) {
            mouseArmed = true;
            updateTouchpadHint();
            return;
        }
        if (trimmed.startsWith("ERR MOUSE_STATUS")) {
            mouseArmed = false;
            updateTouchpadHint();
            return;
        }
        if (trimmed.startsWith("OK ")) {
            String reply = trimmed.substring(3).trim();
            String[] parts = reply.split("\\s+", 2);
            String cmd = parts.length > 0 ? parts[0] : "";
            String detail = parts.length > 1 ? parts[1].trim() : "";
            if (!detail.isEmpty()) {
                setFeedback("✓ " + detail, false);
            } else {
                setFeedback("✓ 已执行 · " + labelFor(cmd), false);
            }
            if (cmd.startsWith("MOUSE_")) {
                mouseArmed = true;
                updateTouchpadHint();
            }
        } else if (trimmed.startsWith("ERR ")) {
            String[] parts = trimmed.split(" ", 3);
            String cmd = parts.length > 1 ? parts[1] : "";
            String message = parts.length > 2 ? parts[2] : "电脑端执行失败";
            setFeedback("✕ " + message, true);
            Toast.makeText(this, message, Toast.LENGTH_LONG).show();
            Log.w(TAG, "Command failed: " + cmd + " / " + message);
            if (cmd.startsWith("MOUSE_") || message.contains("全局鼠标")) {
                mouseArmed = false;
                if (dragHeld) {
                    dragHeld = false;
                    updateDragUi();
                } else {
                    updateTouchpadHint();
                }
            }
        }
    }

    private void onConnectionLost(int seq, String reason) {
        if (seq != generation) return;
        synchronized (socketLock) {
            generation++;
            closeAllLocked();
            state = State.DISCONNECTED;
            lastError = reason + "，点“开启等待连接”可再次接收电脑连接";
        }
        updateConnectionUi();
        setFeedback("连接已断开 · 点上方按钮重新等待", true);
    }

    private void sendCommand(String cmd) {
        final int seq = generation;
        if (state != State.CONNECTED) {
            String hint = state == State.WAITING ? "等待电脑连接后再操作" : "请先开启等待连接";
            setFeedback(hint, true);
            return;
        }
        setFeedback("发送中 · " + labelFor(cmd), false);
        worker.execute(() -> {
            final OutputStream out;
            synchronized (socketLock) {
                if (seq != generation || state != State.CONNECTED) return;
                out = output;
            }
            if (out == null) return;
            try {
                synchronized (socketLock) {
                    out.write((cmd + "\n").getBytes(StandardCharsets.UTF_8));
                    out.flush();
                }
            } catch (IOException e) {
                main.post(() -> {
                    if (seq == generation) onConnectionLost(seq, "蓝牙连接已中断");
                });
            }
        });
    }

    private void stopEverything() {
        synchronized (socketLock) {
            generation++;
            closeAllLocked();
            state = State.DISCONNECTED;
            lastError = "";
        }
        updateConnectionUi();
    }

    private void updateConnectionUi() {
        if (btnConnect == null) return;
        int dotColor;
        int strokeColor;
        if (state == State.CONNECTED) {
            dotColor = Color.parseColor("#25F4EE");
            strokeColor = Color.parseColor("#1F575C");
            tvConnectionTitle.setText("已连接 · 电脑端");
            tvConnectionDetail.setText("电脑端助手在线，可以开始遥控");
            btnConnect.setText("断开连接");
            btnConnect.setBackgroundTintList(android.content.res.ColorStateList.valueOf(
                    Color.parseColor("#2C2C40")));
        } else if (state == State.WAITING) {
            dotColor = Color.parseColor("#FFD166");
            strokeColor = Color.parseColor("#63542C");
            tvConnectionTitle.setText("等待电脑连接…");
            tvConnectionDetail.setText("电脑端点「查找并连接手机」选择这台手机");
            btnConnect.setText("停止等待");
            btnConnect.setBackgroundTintList(android.content.res.ColorStateList.valueOf(
                    Color.parseColor("#2C2C40")));
        } else {
            dotColor = Color.parseColor("#74758B");
            strokeColor = Color.parseColor("#2A2A3B");
            tvConnectionTitle.setText("未连接");
            tvConnectionDetail.setText(lastError.isEmpty()
                    ? "打开电脑端助手，再点下方按钮等待电脑来连接"
                    : lastError);
            btnConnect.setText("开启等待连接");
            btnConnect.setBackgroundTintList(android.content.res.ColorStateList.valueOf(
                    Color.parseColor("#FE2C55")));
        }
        cardConnection.setStrokeColor(strokeColor);
        GradientDrawable dot = (GradientDrawable) statusDot.getBackground().mutate();
        dot.setColor(dotColor);
        if (touchpadView != null) touchpadView.setEnabled(state == State.CONNECTED);
        if (state != State.CONNECTED) {
            dragHeld = false;
            mouseArmed = null;
            pendingDx = 0;
            pendingDy = 0;
            pendingWheel = 0;
        }
        updateDragUi();
        updateTouchpadHint();
    }

    private void setFeedback(String text, boolean warn) {
        if (tvFeedback == null) return;
        tvFeedback.setText(text);
        tvFeedback.setTextColor(Color.parseColor(warn ? "#FFB3BC" : "#9696AC"));
    }

    private String labelFor(String cmd) {
        if (cmd.startsWith("SET_SPEED")) {
            String[] parts = cmd.trim().split("\\s+");
            return parts.length > 1 ? "倍速 " + parts[1] + "x" : "倍速";
        }
        if (cmd.startsWith("MOUSE_CLICK")) {
            if (cmd.contains(" right")) return "鼠标右键";
            if (cmd.contains(" double")) return "鼠标双击";
            return cmd.equals("MOUSE_CLICK") ? "鼠标点击" : "鼠标左键";
        }
        if (cmd.startsWith("MOUSE_DOWN")) return cmd.equals("MOUSE_DOWN") ? "按住鼠标" : "按住鼠标左键";
        if (cmd.startsWith("MOUSE_UP")) return cmd.equals("MOUSE_UP") ? "松开鼠标" : "松开鼠标左键";
        if (cmd.startsWith("MOUSE_MOVE")) return "移动鼠标";
        if (cmd.startsWith("MOUSE_WHEEL")) return "鼠标滚轮";
        if (cmd.equals("MOUSE_STATUS")) return "鼠标权限状态";
        switch (cmd) {
            case "SWIPE_UP":
                return "下一个视频";
            case "SWIPE_DOWN":
                return "上一个视频";
            case "FEATURED":
            case "HOME":
                return "精选";
            case "RECOMMEND":
                return "推荐";
            case "MESSAGES":
                return "消息";
            case "FOLLOWING":
                return "关注";
            case "FRIENDS":
                return "朋友";
            case "MINE":
                return "我的";
            case "WINDOW_FULLSCREEN":
                return "窗口全屏";
            case "TOGGLE_PLAY":
                return "播放/暂停";
            case "TOGGLE_LIKE":
                return "点赞 / 取消点赞";
            case "TOGGLE_COMMENT":
                return "评论 / 关闭评论区";
            case "TOGGLE_FAVORITE":
                return "收藏 / 取消收藏";
            case "TOGGLE_DANMAKU":
                return "弹幕（开 / 关）";
            case "VOLUME_UP":
                return "音量 +";
            case "VOLUME_DOWN":
                return "音量 −";
            case "WINDOW_MINIMIZE":
                return "最小化抖音";
            case "WINDOW_MAXIMIZE":
                return "最大化抖音";
            case "WINDOW_CLOSE":
                return "关闭抖音";
            case "LAUNCH_DOUYIN":
                return "启动抖音";
            default:
                return cmd;
        }
    }

    private static final class MenuOption {
        final String section;
        final String title;
        final String caption;
        final String action;
        final int iconRes;
        final int color;

        MenuOption(String title, String caption, String action, int iconRes, int color) {
            this(null, title, caption, action, iconRes, color);
        }

        MenuOption(String section, String title, String caption, String action, int iconRes, int color) {
            this.section = section;
            this.title = title;
            this.caption = caption;
            this.action = action;
            this.iconRes = iconRes;
            this.color = color;
        }
    }

    private void showOptionsDialog(String title, String subtitle, List<MenuOption> options) {
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(dp(22), dp(8), dp(22), dp(4));

        TextView titleView = new TextView(this);
        titleView.setText(title);
        titleView.setTextColor(Color.parseColor("#F6F6FB"));
        titleView.setTextSize(22f);
        titleView.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        root.addView(titleView);

        TextView subtitleView = new TextView(this);
        subtitleView.setText(subtitle);
        subtitleView.setTextColor(Color.parseColor("#9797AC"));
        subtitleView.setTextSize(12.5f);
        subtitleView.setLineSpacing(dp(2), 1f);
        LinearLayout.LayoutParams subtitleParams = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        subtitleParams.topMargin = dp(5);
        root.addView(subtitleView, subtitleParams);

        boolean compact = options.size() > 4;
        int rowHeight = compact ? dp(50) : dp(62);
        int rowGap = compact ? dp(5) : dp(9);
        int sectionCount = 0;
        String countedSection = null;
        for (MenuOption option : options) {
            if (option.section != null && !option.section.equals(countedSection)) {
                sectionCount++;
                countedSection = option.section;
            }
        }
        int rowsHeight = options.size() * (rowHeight + rowGap) + sectionCount * dp(30);
        ScrollView scroller = new ScrollView(this);
        scroller.setFillViewport(true);
        scroller.setVerticalScrollBarEnabled(false);
        scroller.setOverScrollMode(View.OVER_SCROLL_IF_CONTENT_SCROLLS);
        LinearLayout rows = new LinearLayout(this);
        rows.setOrientation(LinearLayout.VERTICAL);
        scroller.addView(rows);
        root.addView(scroller, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, Math.min(rowsHeight, dp(400))));

        final AlertDialog[] holder = new AlertDialog[1];
        String lastSection = null;
        for (MenuOption option : options) {
            if (option.section != null && !option.section.equals(lastSection)) {
                lastSection = option.section;
                TextView heading = new TextView(this);
                heading.setText(option.section);
                heading.setTextColor(Color.parseColor("#8F8FAE"));
                heading.setTextSize(11.5f);
                heading.setLetterSpacing(0.08f);
                heading.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
                LinearLayout.LayoutParams headingParams = new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT, dp(22));
                headingParams.topMargin = dp(8);
                headingParams.leftMargin = dp(4);
                rows.addView(heading, headingParams);
            }
            MaterialCardView row = new MaterialCardView(this);
            LinearLayout.LayoutParams rowParams = new LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT, rowHeight);
            rowParams.topMargin = rowGap;
            row.setLayoutParams(rowParams);
            row.setCardBackgroundColor(Color.parseColor("#1B1B29"));
            row.setRadius(dp(19));
            row.setStrokeColor(Color.parseColor("#303046"));
            row.setStrokeWidth(dp(1));
            row.setCardElevation(0f);
            row.setClickable(true);
            row.setFocusable(true);
            row.setRippleColor(ColorStateList.valueOf((option.color & 0x00FFFFFF) | 0x33000000));
            row.setContentDescription(option.title);

            LinearLayout content = new LinearLayout(this);
            content.setOrientation(LinearLayout.HORIZONTAL);
            content.setGravity(Gravity.CENTER_VERTICAL);
            content.setPadding(dp(14), 0, dp(12), 0);
            row.addView(content, new LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.MATCH_PARENT));

            ImageView icon = new ImageView(this);
            icon.setImageResource(option.iconRes);
            icon.setImageTintList(ColorStateList.valueOf(option.color));
            icon.setContentDescription(option.title);
            content.addView(icon, new LinearLayout.LayoutParams(dp(28), dp(28)));

            LinearLayout texts = new LinearLayout(this);
            texts.setOrientation(LinearLayout.VERTICAL);
            LinearLayout.LayoutParams textsParams = new LinearLayout.LayoutParams(
                    0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f);
            textsParams.setMarginStart(dp(13));
            content.addView(texts, textsParams);
            TextView rowTitle = new TextView(this);
            rowTitle.setText(option.title);
            rowTitle.setTextColor(Color.parseColor("#F6F6FB"));
            rowTitle.setTextSize(15.5f);
            rowTitle.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
            texts.addView(rowTitle);
            TextView rowCaption = new TextView(this);
            rowCaption.setText(option.caption);
            rowCaption.setTextColor(Color.parseColor("#9292A8"));
            rowCaption.setTextSize(11.5f);
            LinearLayout.LayoutParams capParams = new LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
            capParams.topMargin = dp(1);
            texts.addView(rowCaption, capParams);

            TextView arrow = new TextView(this);
            arrow.setText("›");
            arrow.setTextColor(Color.parseColor("#7D7D98"));
            arrow.setTextSize(22f);
            content.addView(arrow);

            row.setOnClickListener(v -> {
                tap(v);
                if (holder[0] != null) holder[0].dismiss();
                runMenuAction(option.action);
            });
            rows.addView(row);
        }

        holder[0] = new MaterialAlertDialogBuilder(this)
                .setView(root)
                .setNegativeButton("关闭", null)
                .show();
    }

    private void runMenuAction(String action) {
        if (action.startsWith("SET_SPEED ")) {
            selectedSpeed = action.substring("SET_SPEED ".length()).trim();
            if (tvSpeed != null) tvSpeed.setText(selectedSpeed + "x");
        }
        sendCommand(action);
    }

    private void showSpeedMenu() {
        String[] speeds = {"0.75", "1.0", "1.25", "1.5", "1.75", "2.0", "3.0"};
        String[] captions = {"慢放", "正常", "稍快", "较快", "更快", "快速", "三倍速"};
        List<MenuOption> options = new ArrayList<>();
        int accent = Color.parseColor("#FE2C55");
        for (int i = 0; i < speeds.length; i++) {
            String suffix = speeds[i].equals(selectedSpeed) ? " · 当前" : "";
            options.add(new MenuOption(speeds[i] + "x", captions[i] + suffix,
                    "SET_SPEED " + speeds[i], R.drawable.ic_play_pause, accent));
        }
        showOptionsDialog("倍速调节", "选择抖音视频的播放倍速，电脑端会点击倍速菜单完成设置。", options);
    }

    private void showWindowMenu() {
        List<MenuOption> options = new ArrayList<>();
        options.add(new MenuOption("窗口操作", "最小化", "把抖音窗口收到任务栏",
                "WINDOW_MINIMIZE", R.drawable.ic_window_minimize, Color.parseColor("#6EB8FF")));
        options.add(new MenuOption("窗口操作", "最大化", "把抖音窗口铺满当前屏幕",
                "WINDOW_MAXIMIZE", R.drawable.ic_window_maximize, Color.parseColor("#25F4EE")));
        options.add(new MenuOption("窗口操作", "关闭抖音", "模拟点击抖音窗口的关闭按钮",
                "WINDOW_CLOSE", R.drawable.ic_window_close, Color.parseColor("#FF7D91")));
        options.add(new MenuOption("应用", "启动抖音", "没找到抖音时，自动查找安装位置并启动",
                "LAUNCH_DOUYIN", R.drawable.ic_launch, Color.parseColor("#FFD166")));
        showOptionsDialog("窗口控制", "控制电脑上的抖音桌面窗口。点击某一项后会通过蓝牙发送到电脑。", options);
    }

    private void showHelpDialog() {
        String message = "1  先在系统蓝牙里让手机和电脑配对，并打开电脑端「抖控」。\n\n"
                + "2  手机打开「抖控」，点「开启等待连接」，允许“附近设备”权限。"
                + "状态变成「等待电脑连接…」后，保持这个界面。\n\n"
                + "3  电脑端点击「查找并连接手机」，选择这台手机。"
                + "连接成功后，两端都会显示已连接。\n\n"
                + "连接后：「播放控制」最上方是醒目的「播放 / 暂停」，右边是倍速按钮；"
                + "下面是「上一个视频」「下一个视频」、音量 − / + 和「点赞 / 评论 / 收藏 / 弹幕」。\n\n"
                + "「点赞」「评论」「收藏」「弹幕」由电脑识别抖音界面上的对应按钮后点击，不再模拟快捷键。"
                + "点一下执行或打开，再点一下取消或关闭：点赞切换喜欢状态，评论打开或关闭评论区，"
                + "收藏添加或取消收藏，弹幕切换弹幕的显示与关闭。\n\n"
                + "「精选、推荐、消息、关注、朋友、我的」会直达抖音电脑版对应页面。\n\n"
                + "「窗口全屏」点一下进入，再点一下退出；它是抖音的窗口内全屏，"
                + "不是“进入全屏”。「窗口控制」里有最小化、最大化、关闭抖音和启动抖音。\n\n"
                + "小提示：切视频用「推荐」视频流；精选是视频广场。音量 − / + 调的是电脑系统音量。"
                + "电脑端找不到抖音窗口时，会尝试自动查找安装位置并启动。\n\n"
                + "电脑触控板：点手机顶部「电脑触控板」切换，连接后即可使用，不需要在电脑上另外开启。"
                + "滑动触摸区移动鼠标；单指点按 = 左键，双指点按 = 右键，双指上下滑动 = 滚轮。"
                + "下方按键可左键、右键、双击、滚轮；拖动先点「按住左键」，移动到位后再点「松开左键」。"
                + "断开蓝牙或关闭电脑端窗口会自动松开按键。\n\n"
                + "如果电脑端找不到手机：确认手机正停留在「等待电脑连接…」，手机蓝牙已打开；"
                + "仍不行时，在电脑和手机上删除旧配对，保持手机等待状态，再从电脑重新配对。";
        new MaterialAlertDialogBuilder(this)
                .setTitle("三步开始遥控")
                .setMessage(message)
                .setPositiveButton("知道了", null)
                .show();
    }

    private void openBluetoothSettings() {
        try {
            startActivity(new Intent(Settings.ACTION_BLUETOOTH_SETTINGS));
        } catch (Exception e) {
            try {
                startActivity(new Intent(Settings.ACTION_SETTINGS));
            } catch (Exception ignored) {
                Toast.makeText(this, "请手动打开系统蓝牙设置", Toast.LENGTH_SHORT).show();
            }
        }
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    @Override
    protected void onDestroy() {
        synchronized (socketLock) {
            generation++;
            closeAllLocked();
            state = State.DISCONNECTED;
        }
        worker.shutdownNow();
        mouseWorker.shutdownNow();
        main.removeCallbacks(mouseFlushRunnable);
        super.onDestroy();
    }

    @Override
    protected void onPause() {
        super.onPause();
        if (dragHeld) {
            if (state == State.CONNECTED) sendCommand("MOUSE_UP left");
            dragHeld = false;
            updateDragUi();
        }
        resetTouchpadGesture();
    }
}
