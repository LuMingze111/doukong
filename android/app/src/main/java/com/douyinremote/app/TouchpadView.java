package com.douyinremote.app;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.util.AttributeSet;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;

/**
 * Relative touchpad surface. Single finger moves, tap = left click, two-finger tap = right
 * click, two-finger vertical drag = wheel. Touch events never leave this view.
 */
public class TouchpadView extends View {
    public interface Listener {
        void onMove(int dx, int dy);
        void onWheel(int delta);
        void onLeftClick();
        void onRightClick();
    }

    private static final float SENSITIVITY = 1.15f;

    private Listener listener;
    private final int touchSlop;
    private final float scrollStep;
    private final float density;
    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);

    private long downTime;
    private boolean touching;
    private boolean moved;
    private boolean multi;
    private boolean multiMoved;
    private boolean tapsEnabled = true;
    private int maxPointers;
    private float lastX;
    private float lastY;
    private float lastMultiY;
    private float totalTravel;
    private float multiTravel;
    private float scrollAccum;
    private float moveAccumX;
    private float moveAccumY;

    public TouchpadView(Context context) {
        this(context, null);
    }

    public TouchpadView(Context context, AttributeSet attrs) {
        super(context, attrs);
        density = getResources().getDisplayMetrics().density;
        touchSlop = ViewConfiguration.get(context).getScaledTouchSlop();
        scrollStep = 26f * density;
        setFocusable(true);
        setClickable(true);
    }

    public void setListener(Listener listener) {
        this.listener = listener;
    }

    public void setTapsEnabled(boolean enabled) {
        tapsEnabled = enabled;
    }

    public void resetGesture() {
        touching = false;
        moved = false;
        multi = false;
        multiMoved = false;
        scrollAccum = 0;
        moveAccumX = 0;
        moveAccumY = 0;
        invalidate();
    }

    private float averageY(MotionEvent event) {
        int count = event.getPointerCount();
        float total = 0;
        for (int i = 0; i < count; i++) total += event.getY(i);
        return total / Math.max(1, count);
    }

    @Override
    public boolean onTouchEvent(MotionEvent event) {
        if (!isEnabled() || listener == null) return false;
        if (getParent() != null) getParent().requestDisallowInterceptTouchEvent(true);
        switch (event.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                touching = true;
                moved = false;
                multi = false;
                multiMoved = false;
                maxPointers = 1;
                downTime = event.getEventTime();
                lastX = event.getX();
                lastY = event.getY();
                totalTravel = 0;
                multiTravel = 0;
                scrollAccum = 0;
                moveAccumX = 0;
                moveAccumY = 0;
                invalidate();
                break;
            case MotionEvent.ACTION_POINTER_DOWN:
                maxPointers = Math.max(maxPointers, event.getPointerCount());
                if (event.getPointerCount() >= 2) {
                    multi = true;
                    lastMultiY = averageY(event);
                    scrollAccum = 0;
                }
                break;
            case MotionEvent.ACTION_MOVE:
                if (event.getPointerCount() >= 2) {
                    multi = true;
                    maxPointers = Math.max(maxPointers, event.getPointerCount());
                    float average = averageY(event);
                    float dy = average - lastMultiY;
                    lastMultiY = average;
                    multiTravel += Math.abs(dy);
                    if (multiTravel > touchSlop) multiMoved = true;
                    scrollAccum += dy;
                    while (scrollAccum >= scrollStep) {
                        scrollAccum -= scrollStep;
                        listener.onWheel(120);
                    }
                    while (scrollAccum <= -scrollStep) {
                        scrollAccum += scrollStep;
                        listener.onWheel(-120);
                    }
                } else if (!multi) {
                    float x = event.getX();
                    float y = event.getY();
                    float dx = x - lastX;
                    float dy = y - lastY;
                    lastX = x;
                    lastY = y;
                    totalTravel += (float) Math.hypot(dx, dy);
                    if (!moved && totalTravel > touchSlop) moved = true;
                    if (moved) {
                        moveAccumX += dx * SENSITIVITY;
                        moveAccumY += dy * SENSITIVITY;
                        int ix = (int) moveAccumX;
                        int iy = (int) moveAccumY;
                        if (ix != 0 || iy != 0) {
                            moveAccumX -= ix;
                            moveAccumY -= iy;
                            listener.onMove(ix, iy);
                        }
                    }
                }
                break;
            case MotionEvent.ACTION_POINTER_UP:
                // Keep `multi` set: lifting one finger must not start a big single move.
                break;
            case MotionEvent.ACTION_UP:
                long elapsed = event.getEventTime() - downTime;
                if (tapsEnabled && !moved && elapsed < 350 && !multi) {
                    performClick();
                    listener.onLeftClick();
                } else if (tapsEnabled && multi && !multiMoved && maxPointers == 2 && elapsed < 450) {
                    performClick();
                    listener.onRightClick();
                }
                touching = false;
                invalidate();
                if (getParent() != null) getParent().requestDisallowInterceptTouchEvent(false);
                break;
            case MotionEvent.ACTION_CANCEL:
                touching = false;
                invalidate();
                if (getParent() != null) getParent().requestDisallowInterceptTouchEvent(false);
                break;
        }
        return true;
    }

    @Override
    public boolean performClick() {
        super.performClick();
        performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP);
        return true;
    }

    @Override
    protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        float cx = getWidth() / 2f;
        float cy = getHeight() / 2f;
        paint.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        paint.setTextAlign(Paint.Align.CENTER);
        paint.setColor(Color.parseColor(touching ? "#B6B6CC" : "#DEDEEF"));
        paint.setTextSize(18f * getResources().getDisplayMetrics().scaledDensity);
        canvas.drawText("单指滑动 · 移动鼠标", cx, cy - 20f * density, paint);

        paint.setTypeface(Typeface.create("sans-serif", Typeface.NORMAL));
        paint.setTextSize(12f * getResources().getDisplayMetrics().scaledDensity);
        paint.setColor(Color.parseColor(touching ? "#7E7E98" : "#A5A5BE"));
        canvas.drawText("单指点按 = 左键   ·   双指点按 = 右键", cx, cy + 14f * density, paint);
        canvas.drawText("双指上下滑动 = 滚轮", cx, cy + 38f * density, paint);

        paint.setTextSize(10.5f * getResources().getDisplayMetrics().scaledDensity);
        paint.setColor(Color.parseColor("#686882"));
        canvas.drawText("拖动：点下方「按住左键」，移动手指后再松开", cx,
                getHeight() - 22f * density, paint);
    }
}
